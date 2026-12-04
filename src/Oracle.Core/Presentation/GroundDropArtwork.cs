namespace Oracle.Core;

/// <summary>The native item part's transparent OBJ pixels.</summary>
public static class GroundDropArtwork
{
    public const int Size = 16;

    /// <summary>Load the original item part's sprite for the specified game.</summary>
    public static byte[] Read(Stream source, Game game, byte kind)
    {
        Span<byte> header = stackalloc byte[7];
        var pixels = new byte[Size * Size * 4];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORIP"u8) || header[4] != 1 ||
                header[5] != (byte)game || header[6] != kind)
                throw new InvalidDataException("This ground item pack does not match the game or item.");
            source.ReadExactly(pixels);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in ground item pack.");
            return pixels;
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated ground item pack.", error);
        }
    }
}
