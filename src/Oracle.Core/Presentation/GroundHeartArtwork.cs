namespace Oracle.Core;

/// <summary>The native heart part's transparent OBJ pixels.</summary>
public static class GroundHeartArtwork
{
    public const int Size = 16;

    /// <summary>Load the original item part's sprite for the specified game.</summary>
    public static byte[] Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[7];
        var pixels = new byte[Size * Size * 4];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORIP"u8) || header[4] != 1 ||
                header[5] != (byte)game || header[6] != GroundItemDrop.Heart)
                throw new InvalidDataException("This ground heart pack does not match the game.");
            source.ReadExactly(pixels);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in ground heart pack.");
            return pixels;
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated ground heart pack.", error);
        }
    }
}
