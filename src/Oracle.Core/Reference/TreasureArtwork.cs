namespace Oracle.Core;

/// <summary>One rendered original treasure object, indexed by its graphics descriptor.</summary>
public static class TreasureArtwork
{
    public const int Size = 24;

    public static byte[] Read(Stream source, byte graphics)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORTI\x01"u8) || reader.ReadByte() != graphics)
            throw new InvalidDataException("This treasure art does not match the imported graphics descriptor.");
        var pixels = reader.ReadBytes(Size * Size * 4);
        if (pixels.Length != Size * Size * 4 || source.ReadByte() != -1)
            throw new InvalidDataException("Incorrect treasure artwork length.");
        return pixels;
    }
}
