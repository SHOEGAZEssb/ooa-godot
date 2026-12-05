namespace Oracle.Core;

/// <summary>Native foreground blades drawn over a grounded actor on a grass metatile.</summary>
public sealed class GrassCoverArtwork
{
    public const int Size = 24;

    private readonly byte _firstTile;
    private readonly byte _tileCount;
    private readonly byte[][] _frames;

    private GrassCoverArtwork(byte firstTile, byte tileCount, byte[][] frames)
        => (_firstTile, _tileCount, _frames) = (firstTile, tileCount, frames);

    /// <summary>Look up grass by live metatile, independently of movement slowdown.</summary>
    public bool Contains(byte metatile) => (uint)(metatile - _firstTile) < _tileCount;

    /// <summary>The native coverage flips when pixel X and Y differ in bit two.</summary>
    public static int Phase(int x, int y) => ((x ^ y) >> 2) & 1;

    /// <summary>Read a seasonal cover orientation; Ages uses the green pair for every season.</summary>
    public ReadOnlySpan<byte> Pixels(Season season, int phase) => _frames[(_frames.Length == 2 ? 0 : (int)season * 2) + phase];

    /// <summary>Read the native grass coverage pack for the requested game.</summary>
    public static GrassCoverArtwork Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORGC\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("This grass artwork does not match the selected game.");
        var firstTile = reader.ReadByte();
        var tileCount = reader.ReadByte();
        if (tileCount == 0 || firstTile + tileCount > 256)
            throw new InvalidDataException("Invalid grass metatile range.");
        const int frameBytes = Size * Size * 4;
        var frames = new byte[game == Game.Ages ? 2 : 8][];
        for (var index = 0; index < frames.Length; index++)
        {
            frames[index] = reader.ReadBytes(frameBytes);
            if (frames[index].Length != frameBytes)
                throw new InvalidDataException("Incomplete grass cover artwork.");
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected grass cover data.");
        return new(firstTile, tileCount, frames);
    }
}
