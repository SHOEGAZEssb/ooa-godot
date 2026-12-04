using System.IO.Compression;

namespace Oracle.Core;

/// <summary>The original shared cinematic lightning animation and its local cue policy.</summary>
public sealed class SceneLightningArtwork
{
    private readonly byte[] _starts;
    private readonly bool _replaceCue;

    private SceneLightningArtwork(BinaryReader data)
    {
        Width = data.ReadByte();
        Height = data.ReadByte();
        AnchorX = data.ReadByte();
        AnchorY = data.ReadByte();
        Duration = data.ReadByte();
        CueAge = data.ReadByte();
        var mode = data.ReadByte();
        var count = data.ReadByte();
        if (Width is 0 or > 64 || Height is 0 or > 128 || AnchorX >= Width || AnchorY >= Height ||
            CueAge >= Duration || count is 0 or > 32 || mode > 1)
            throw new InvalidDataException("Invalid lightning animation timing or geometry.");
        _replaceCue = mode == 1;
        _starts = data.ReadBytes(count);
        if (_starts.Length != count || _starts[^1] >= Duration)
            throw new InvalidDataException("Incomplete lightning poses.");
        for (var i = 1; i < count; i++)
            if (_starts[i] <= _starts[i - 1])
                throw new InvalidDataException("Unsorted lightning poses.");
        var records = new byte[count][];
        for (var i = 0; i < records.Length; i++)
        {
            records[i] = new byte[Width * Height * 4];
            data.BaseStream.ReadExactly(records[i]);
        }
        Frames = records;
        if (data.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after lightning artwork.");
    }

    public int Width { get; }
    public int Height { get; }
    public int AnchorX { get; }
    public int AnchorY { get; }
    public int Duration { get; }
    public int CueAge { get; }
    public IReadOnlyList<byte[]> Frames { get; }

    internal int? FrameAt(int age)
    {
        if (age >= Duration || age < _starts[0])
            return null;
        var index = Array.BinarySearch(_starts, (byte)age);
        return index >= 0 ? index : ~index - 1;
    }

    internal byte ApplyCue(byte old, byte cue)
        => cue == 0 ? old : _replaceCue ? byte.MaxValue : (byte)(old | cue);

    public static SceneLightningArtwork Read(Stream source, Game game)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(5).AsSpan().SequenceEqual("ORLT\x01"u8) || header.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid lightning artwork.");
        using var zip = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        using var data = new BinaryReader(zip);
        return new(data);
    }
}

public readonly record struct SceneStrike(byte X, byte Y, byte Cue, sbyte StartAge = 0);

/// <summary>One instance of the common part, with no room or game-specific progression.</summary>
public sealed class SceneLightningStrike(SceneLightningArtwork artwork, SceneStrike origin)
{
    public SceneStrike Origin { get; } = origin;
    public int Age { get; private set; } = origin.StartAge;
    public int? Frame => artwork.FrameAt(Age);
    public bool Complete => Age >= artwork.Duration;

    public byte Advance(byte currentCues)
    {
        if (!Complete && ++Age == artwork.CueAge)
            return artwork.ApplyCue(currentCues, Origin.Cue);
        return currentCues;
    }
}
