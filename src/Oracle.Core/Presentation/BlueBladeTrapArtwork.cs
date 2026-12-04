namespace Oracle.Core;

/// <summary>The native blue blade trap sprite and palette for one game.</summary>
public static class BlueBladeTrapArtwork
{
    public const int Size = 24;

    public static byte[] Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORBT\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid blue blade trap artwork.");
        var pixels = new byte[Size * Size * 4];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing blue blade trap artwork.");
        return pixels;
    }
}
