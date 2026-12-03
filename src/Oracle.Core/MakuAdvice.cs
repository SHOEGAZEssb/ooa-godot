using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Original publication frames for one repeatable, unlinked Ages advice conversation.</summary>
public sealed class MakuAdvice
{
    public const int Left = 8;
    public const int Top = 80;
    public const int Width = 144;
    public const int Height = 40;
    private const int PixelBytes = Width * Height * 3;
    private const byte AdviceIndex = 3;

    private readonly byte[][] _art;
    private readonly DialogueFrame[] _timeline;
    private int _tick = -1;
    private bool _arrowState;
    private bool _showArrow;

    private enum InputGate : byte { Timed, NextPage, Close }
    private readonly record struct DialogueFrame(ushort Image, InputGate Gate, ushort Arrow);

    private MakuAdvice(byte[][] art, DialogueFrame[] timeline) => (_art, _timeline) = (art, timeline);

    public byte? MapAdvice { get; private set; }
    public bool IsOpen => _tick >= 0;
    public bool AwaitsInput => IsOpen && _timeline[_tick].Gate != InputGate.Timed;
    public int? ImageIndex => IsOpen ? (_showArrow ? _timeline[_tick].Arrow : _timeline[_tick].Image) : null;
    public int ImageCount => _art.Length;
    public ReadOnlySpan<byte> RenderRgb(int index) => _art[index];

    /// <summary>Test the original interaction point ten pixels ahead of grounded Link.</summary>
    public bool TryOpen(byte room, MakuWarpPhase phase, WalkingPosition position, byte facing, bool aPressed)
    {
        if (IsOpen || room != MakuWalk.TreeRoom || phase != MakuWarpPhase.Walking || !aPressed)
            return false;

        var (dx, dy) = facing switch
        {
            0 => (0, -10),
            1 => (10, 0),
            2 => (0, 10),
            3 => (-10, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(facing)),
        };
        var x = ((position.X >> 8) + dx) & 255;
        var y = ((position.Y >> 8) + dy) & 255;
        if (Math.Abs(x - 0x50) >= 8 || Math.Abs(y - 0x40) >= 8)
            return false;

        MapAdvice = AdviceIndex;
        _arrowState = true;
        _showArrow = false;
        _tick = 0;
        return true;
    }

    /// <summary>Advance the visible dialogue, pausing for input only at the original boundaries.</summary>
    public void Tick(bool aOrBPressed, bool otherPressed = false, int frameCounter = 1)
    {
        if (!IsOpen)
            return;

        var gate = _timeline[_tick].Gate;
        if (gate == InputGate.NextPage && !aOrBPressed)
        {
            if ((frameCounter & 15) == 0)
            {
                _arrowState = !_arrowState;
                _showArrow = _arrowState;
            }
            return;
        }

        if (gate == InputGate.Close && !aOrBPressed && !otherPressed)
            return;

        _showArrow = false;
        if (++_tick == _timeline.Length)
            _tick = -1;
    }

    public static MakuAdvice Read(Stream source)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORDG"u8) || header.ReadByte() != 2 ||
                header.ReadByte() != Left || header.ReadByte() != Top || header.ReadByte() != Width ||
                header.ReadByte() != Height || header.ReadByte() != AdviceIndex)
                throw new InvalidDataException("Not a native Ages Maku advice capture.");

            var ticks = header.ReadUInt16();
            var images = header.ReadUInt16();
            if (ticks is 0 or > 2048 || images is 0 or > 256)
                throw new InvalidDataException("Invalid Maku advice capture size.");

            using var expanded = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            using var reader = new BinaryReader(expanded);
            var timeline = new DialogueFrame[ticks];
            for (var index = 0; index < ticks; index++)
            {
                var image = reader.ReadUInt16();
                var gate = (InputGate)reader.ReadByte();
                var arrow = reader.ReadUInt16();
                if (image >= images || gate > InputGate.Close ||
                    (gate == InputGate.NextPage ? arrow >= images : arrow != ushort.MaxValue))
                    throw new InvalidDataException("Invalid Maku advice publication frame.");
                timeline[index] = new DialogueFrame(image, gate, arrow);
            }
            var frames = new byte[images][];
            for (var index = 0; index < images; index++)
            {
                frames[index] = reader.ReadBytes(PixelBytes);
                if (frames[index].Length != PixelBytes)
                    throw new InvalidDataException("Truncated Maku advice image.");
            }
            if (expanded.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Maku advice capture.");
            return new MakuAdvice(frames, timeline);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Maku advice capture.", error);
        }
    }
}
