namespace Oracle.Core;

/// <summary>The native hanging Gasha nut sprite.</summary>
public sealed class GashaNutArtwork
{
    public const int Size = 24;
    private readonly byte[] _rgba;

    private GashaNutArtwork(byte[] rgba) => _rgba = rgba;

    public ReadOnlySpan<byte> Pixels => _rgba;

    public static GashaNutArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORGN\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Gasha nut artwork.");
        var pixels = new byte[Size * Size * 4];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data after Gasha nut artwork.");
        return new(pixels);
    }
}
