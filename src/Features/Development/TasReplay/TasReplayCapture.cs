using System.Buffers;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Oracles;

/// <summary>Validation-only capture at application update and post-draw boundaries.</summary>
internal sealed class TasReplayCapture : IDisposable
{
    internal const int Width = 160, Height = 144;
    internal const int InputAdmissionMismatchExitCode = 3;
    private static readonly string[] Actions =
        ["attack", "item", "map", "inventory", "move_right", "move_left", "move_up", "move_down"];
    private static readonly string[][] ActionMasks = Enumerable.Range(0, 256)
        .Select(mask => Actions.Where((_, bit) => (mask & (1 << bit)) != 0).ToArray()).ToArray();
    private readonly StreamReader? _input;
    private readonly Func<string?>? _liveInput;
    private readonly string _output;
    private readonly StreamWriter? _trace;
    private readonly Stream _logic;
    private readonly ArrayBufferWriter<byte> _logicBuffer = new(0x8000);
    private readonly Utf8JsonWriter _logicWriter;
    private readonly bool _compactSlotRows;
    private readonly Channel<LogicRow>? _queuedRows;
    private readonly Task? _logicTask;
    private Dictionary<string, TasObjectSlot[]>? _previousSlots;
    private readonly GZipStream? _pixels;
    private readonly byte[] _rgb = new byte[Width * Height * 3];
    private readonly Dictionary<(OracleGame, int), OracleSaveData> _files = [];
    private readonly int _firstCaptureFrame;
    private readonly int _firstSlotUpdate;
    private int _frame;
    private int _plannedFrame;
    private int _line;
    private int _updateCount;
    private int _previousCaptureCount;
    private byte _held, _pressed;

    internal bool CapturePixels => _pixels is not null;
    internal bool DisplayFrames { get; }
    internal int PlannedFrames => _plannedFrame;
    internal int UpdateCount => _updateCount;
    internal byte Held => _held;
    internal byte Pressed => _pressed;
    internal bool CaptureObjectSlots { get; }
    internal bool IncludeRawSlots { get; }
    internal TasRawSlotCache? RawSlotCache { get; }
    internal bool CaptureSlotsForNextUpdate => CaptureObjectSlots && _updateCount >= _firstSlotUpdate;

    internal TasReplayCapture(string input, string output, bool capturePixels, bool captureObjectSlots = false,
        int firstCaptureFrame = 0, int firstSlotUpdate = 0, bool livePlayback = false,
        bool fullSlotRows = false, Func<string?>? liveInput = null, bool projectionOnlySlots = false)
    {
        DisplayFrames = capturePixels || livePlayback;
        if (projectionOnlySlots && (!captureObjectSlots || DisplayFrames || fullSlotRows || liveInput is not null))
            throw new ArgumentException("Projection-only slots require a compact headless object-state capture.");
        if (firstCaptureFrame < 0 || !DisplayFrames && firstCaptureFrame != 0)
            throw new ArgumentOutOfRangeException(nameof(firstCaptureFrame));
        if (firstSlotUpdate < 0 || firstSlotUpdate != 0 && (!capturePixels || !captureObjectSlots || firstCaptureFrame == 0))
            throw new ArgumentOutOfRangeException(nameof(firstSlotUpdate), "Only a windowed pixel capture may omit earlier slot diagnostics.");
        _firstCaptureFrame = firstCaptureFrame;
        _firstSlotUpdate = firstSlotUpdate;
        Directory.CreateDirectory(output);
        _output = output;
        CaptureObjectSlots = captureObjectSlots;
        IncludeRawSlots = !projectionOnlySlots;
        RawSlotCache = captureObjectSlots && IncludeRawSlots ? new TasRawSlotCache() : null;
        _compactSlotRows = captureObjectSlots && !DisplayFrames && !fullSlotRows;
        _liveInput = liveInput;
        if (liveInput is null) _input = File.OpenText(input);
        string logicPath = Path.Combine(output, captureObjectSlots ? "clone-updates.jsonl.gz" : "clone-updates.jsonl");
        Stream logicStream = liveInput is not null ? Stream.Null :
            new FileStream(logicPath, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.Read);
        _logic = captureObjectSlots
            ? new GZipStream(logicStream, CompressionLevel.Fastest) : logicStream;
        _logicWriter = new Utf8JsonWriter(_logicBuffer);
        if (_compactSlotRows)
        {
            // Complete snapshots are captured synchronously on the update
            // thread. Only serialization and lossless file compression move
            // to a bounded producer/consumer queue.
            _queuedRows = Channel.CreateBounded<LogicRow>(new BoundedChannelOptions(512)
            {
                SingleReader = true, SingleWriter = true
            });
            _logicTask = Task.Run(WriteQueuedRows);
        }
        if (capturePixels)
        {
            _trace = new StreamWriter(File.Open(Path.Combine(output, "clone.jsonl"), FileMode.CreateNew));
            _pixels = new GZipStream(File.Open(Path.Combine(output, "clone.rgb.gz"), FileMode.CreateNew),
                CompressionLevel.Fastest);
        }
    }

    internal OracleSaveData? Load(OracleGame game, int slot) =>
        _files.TryGetValue((game, slot), out var save) ? save.Copy() : null;

    internal SaveResult Store(int slot, OracleSaveData save)
    {
        _files[(save.Game, slot)] = save.Copy();
        return SaveResult.Succeeded;
    }

    internal void Erase(OracleGame game, int slot) => _files.Remove((game, slot));

    internal bool TryReadRow(out bool advance, out bool capture)
    {
        advance = true;
        capture = true;
        var line = _liveInput is not null ? _liveInput() : _input!.ReadLine();
        if (line is null) return false;
        _line++;
        var fields = line.Split('\t');
        if (fields.Length is < 2 or > 4 || !byte.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out _held)
            || !byte.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out _pressed))
            throw new InvalidDataException($"Invalid TAS input on line {_line}; expected two byte masks.");
        if (fields.Length >= 3)
        {
            advance = fields[2] switch
            {
                "1" => true,
                "0" => false,
                _ => throw new InvalidDataException($"Invalid TAS update marker on line {_line}.")
            };
        }
        if (fields.Length == 4)
        {
            capture = fields[3] switch
            {
                "1" => true,
                "0" when advance => false,
                _ => throw new InvalidDataException($"Invalid TAS capture marker on line {_line}.")
            };
        }
        return true;
    }

    // Every capture-plan row still advances its original logical update or
    // display continuation. Only the costly viewport readback is omitted
    // before the requested frame range; state traces remain global.
    internal bool ShouldCaptureImage(bool scheduled)
    {
        if (!scheduled || !DisplayFrames) return false;
        if (_plannedFrame++ >= _firstCaptureFrame)
        {
            // Every displayed picture must have its consumed update's complete slot diagnostics.
            if (_firstSlotUpdate != 0 && _updateCount <= _firstSlotUpdate)
                throw new InvalidDataException("The selected picture precedes the requested object-slot diagnostic start.");
            return true;
        }
        _previousCaptureCount = _updateCount;
        return false;
    }

    internal void ApplyInput(ApplicationInputBuffer input) => ApplyInput(input, _held, _pressed);

    internal static void ApplyInput(ApplicationInputBuffer input, byte held, byte pressed)
    {
        var movement = new Vector2(((held >> 4) & 1) - ((held >> 5) & 1),
            ((held >> 7) & 1) - ((held >> 6) & 1));
        input.Clear();
        input.CaptureSample(ActionMasks[held], ActionMasks[pressed], movement);
    }

    internal void RecordInputAdmissionMismatch(object state)
    {
        File.WriteAllText(Path.Combine(_output, "input-admission-mismatch.json"), JsonSerializer.Serialize(new
        {
            reason = "object_pass_suspended",
            update = _updateCount,
            plan_line = _line,
            capture_frame = CapturePixels ? (int?)_plannedFrame : null,
            held = _held,
            pressed = _pressed,
            state
        }));
    }

    /// <summary>Lossless consecutive-update transport for state-only captures.
    /// No slot observation is skipped; unchanged records retain their exact prior value.</summary>
    internal object? EncodeObjectSlots(Dictionary<string, TasObjectSlot[]>? slots)
    {
        if (!_compactSlotRows) return slots;
        var previous = _previousSlots;
        _previousSlots = slots;
        if (slots is null || previous is null) return slots;
        var changed = new List<TasObjectSlot>();
        foreach (var (pool, records) in slots)
        {
            var prior = previous[pool];
            for (int i = 0; i < records.Length; i++)
                if (!records[i].SameSnapshot(prior[i])) changed.Add(records[i]);
        }
        return new { delta_from = _updateCount - 1, changed };
    }

    private readonly record struct LogicRow(int update, byte held, byte pressed, object state);

    internal void RecordUpdate(object state)
    {
        var row = new LogicRow(_updateCount++, _held, _pressed, state);
        if (_liveInput is not null) return;
        if (_queuedRows is null) WriteLogicRow(row);
        else if (!_queuedRows.Writer.TryWrite(row))
            _queuedRows.Writer.WriteAsync(row).AsTask().GetAwaiter().GetResult();
    }

    private async Task WriteQueuedRows()
    {
        try
        {
            await foreach (var row in _queuedRows!.Reader.ReadAllAsync())
            {
                WriteLogicRow(row);
                // Permit a concurrent reader to consume completed rows.
                if ((row.update & 0x1ff) == 0x1ff) _logic.Flush();
            }
        }
        catch (Exception error)
        {
            _queuedRows!.Writer.TryComplete(error);
            throw;
        }
    }

    private void WriteLogicRow(LogicRow row)
    {
        // Preserve the full JSON row while avoiding a UTF-16 intermediate
        // string and reusing the UTF-8 staging buffer between updates.
        _logicBuffer.ResetWrittenCount();
        _logicWriter.Reset(_logicBuffer);
        JsonSerializer.Serialize(_logicWriter, row);
        _logicWriter.Flush();
        _logicBuffer.GetSpan(1)[0] = (byte)'\n';
        _logicBuffer.Advance(1);
        _logic.Write(_logicBuffer.WrittenSpan);
    }

    internal void WriteImage(Image image, object state)
    {
        if (_pixels is null || _trace is null)
            throw new InvalidOperationException("The state-only replay cannot record images.");
        if (image.GetWidth() != Width || image.GetHeight() != Height)
            throw new InvalidDataException($"Replay needs a {Width}x{Height} viewport, not {image.GetWidth()}x{image.GetHeight()}.");
        image.Convert(Image.Format.Rgb8);
        image.GetData().AsSpan().CopyTo(_rgb);
        _pixels.Write(_rgb);
        _trace.WriteLine(JsonSerializer.Serialize(new
        {
            frame = _frame++,
            held = _held,
            pressed = _pressed,
            advanced = _updateCount != _previousCaptureCount,
            update_count = _updateCount,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(_rgb)),
            state
        }));
        _previousCaptureCount = _updateCount;
    }

    public void Dispose()
    {
        _input?.Dispose();
        _trace?.Dispose();
        _queuedRows?.Writer.TryComplete();
        try { _logicTask?.GetAwaiter().GetResult(); }
        finally
        {
            _logicWriter.Dispose();
            _logic.Dispose();
        }
        _pixels?.Dispose();
    }
}
