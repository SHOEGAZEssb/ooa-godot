namespace Oracle.Core;

/// <summary>Native moving floor block for one tileset and the game's shared reveal puff frames.</summary>
public sealed record FloorPartArtwork(string BlockTileset, byte[] BlockRgba, IReadOnlyList<byte[]> RevealPuffRgba)
{
    public const int Size = RoomRevealPuff.Size;
    private const int FrameBytes = Size * Size * 4;

    /// <summary>Read the native artwork independently of any room replay.</summary>
    public static FloorPartArtwork Read(Stream source, Game game)
    {
        var header = new byte[12];
        source.ReadExactly(header);
        if (!header.AsSpan(0, 4).SequenceEqual("ORBA"u8) || header[4] != 1 || header[5] != (byte)game)
            throw new InvalidDataException("Invalid floor part artwork header.");
        var sprite = ReadFrame();
        var puffs = new byte[RoomRevealPuff.Duration][];
        for (var index = 0; index < puffs.Length; index++)
            puffs[index] = ReadFrame();
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after floor part artwork.");
        return new(Convert.ToHexString(header.AsSpan(6)).ToLowerInvariant(), sprite, puffs);

        byte[] ReadFrame()
        {
            var pixels = new byte[FrameBytes];
            source.ReadExactly(pixels);
            return pixels;
        }
    }
}
