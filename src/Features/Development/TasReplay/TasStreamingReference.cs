using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Oracles;

/// <summary>Demand-driven native producer. Only the current LCD interval and its entries are retained.</summary>
internal sealed class TasStreamingReference : IDisposable
{
    private readonly Process _process;
    private readonly Queue<string> _rows = new();
    private readonly Queue<JsonElement> _updates = new();
    private byte[]? _rgb;
    private int _frame = -1, _pictureUpdateCount;
    private bool _ended, _disposed;
    private bool _reportedDifference;
    internal JsonElement Snapshot { get; private set; }
    internal JsonElement Comparison { get; private set; }

    internal TasStreamingReference(string config)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(config));
        var command = document.RootElement.GetProperty("command").EnumerateArray()
            .Select(arg => arg.GetString() ?? throw new InvalidDataException("Invalid native command argument.")).ToArray();
        if (command.Length == 0) throw new InvalidDataException("Missing native command.");
        var start = new ProcessStartInfo(command[0])
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        };
        foreach (string arg in command.Skip(1)) start.ArgumentList.Add(arg);
        _process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Gambatte producer.");
        _process.StandardInput.AutoFlush = true;
    }

    private JsonElement Exchange(object request)
    {
        _process.StandardInput.WriteLine(JsonSerializer.Serialize(request));
        string? line = _process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        if (line is null) throw new EndOfStreamException("The native producer exited without a terminal message.");
        using var document = JsonDocument.Parse(line);
        var result = document.RootElement;
        if (result.GetProperty("kind").GetString() == "error")
            throw new InvalidDataException("Native replay: " + result.GetProperty("message").GetString());
        return result.Clone();
    }

    internal string? ReadPlanRow()
    {
        if (_rows.Count != 0) return _rows.Dequeue();
        if (_ended) return null;
        if (_updates.Count != 0) throw new InvalidDataException("Uncompared native entries before the next paint.");
        var batch = Exchange(new { op = "next" });
        string? kind = batch.GetProperty("kind").GetString();
        if (kind == "end") { _ended = true; return null; }
        if (kind is not ("paint" or "tail")) throw new InvalidDataException("Expected a native paint or terminal update batch.");
        foreach (var update in batch.GetProperty("updates").EnumerateArray()) _updates.Enqueue(update);
        foreach (var row in batch.GetProperty("rows").EnumerateArray())
            _rows.Enqueue(row.GetString() ?? throw new InvalidDataException("Invalid native input row."));
        if (_rows.Count == 0) throw new InvalidDataException("Empty native update batch.");
        if (kind == "paint")
        {
            var picture = batch.GetProperty("picture");
            if (picture.GetProperty("frame").GetInt32() != _frame + 1)
                throw new InvalidDataException("Native LCD frame is out of sequence.");
            _frame++;
            _pictureUpdateCount = picture.GetProperty("update_count").GetInt32();
            _rgb = batch.GetProperty("rgb").GetBytesFromBase64();
            if (_rgb.Length != TasReplayCapture.Width * TasReplayCapture.Height * 3)
                throw new InvalidDataException("Incomplete native LCD frame.");
        }
        return _rows.Dequeue();
    }

    internal void ObserveUpdate(int count, byte held, byte pressed, object clone)
    {
        if (!_updates.TryDequeue(out var native) || native.GetProperty("update").GetInt32() != count - 1)
            throw new InvalidDataException($"Missing native entry for clone update {count - 1}.");
        Snapshot = native;
        Comparison = Exchange(new { op = "compare", update = count - 1, held, pressed, state = clone });
        if (Comparison.GetProperty("kind").GetString() != "compared" || Comparison.GetProperty("update").GetInt32() != count - 1)
            throw new InvalidDataException("Native comparison response is out of sequence.");
        var firstDifference = Comparison.GetProperty("first_difference");
        if (!_reportedDifference && firstDifference.ValueKind == JsonValueKind.Object)
        {
            _reportedDifference = true;
            GD.Print($"TAS first live state difference: {firstDifference.GetRawText()}");
        }
    }

    internal Image ReadFrame(int frame, int count)
    {
        if (_rgb is null || _frame != frame || _pictureUpdateCount != count || _updates.Count != 0 || _rows.Count != 0)
            throw new InvalidDataException($"Native picture {frame} is not aligned with clone entry count {count}.");
        return Image.CreateFromData(TasReplayCapture.Width, TasReplayCapture.Height, false, Image.Format.Rgb8, _rgb);
    }

    internal double VisualSimilarity(Image clone) => TasLiveReference.VisualSimilarity(
        _rgb ?? throw new InvalidDataException("No native picture."), clone);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (!_process.HasExited)
            {
                try { _process.StandardInput.WriteLine("{\"op\":\"close\"}"); }
                catch (IOException) { }
                if (!_process.WaitForExit(1000))
                {
                    try { _process.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) when (_process.HasExited) { }
                }
            }
        }
        finally { _process.Dispose(); }
    }
}
