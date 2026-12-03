namespace Oracle.Core;

/// <summary>Original Link pose for an item presentation held above his head.</summary>
public static class HeldItemPose
{
    public const int Size = 24;

    public static byte[] Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORLP\x01"u8))
            throw new InvalidDataException("This is not a native held-item pose.");
        var pixels = reader.ReadBytes(Size * Size * 4);
        if (pixels.Length != Size * Size * 4 || source.ReadByte() != -1)
            throw new InvalidDataException("Incorrect held-item pose length.");
        return pixels;
    }
}
