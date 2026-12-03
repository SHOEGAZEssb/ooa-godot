namespace Oracle.Core;

/// <summary>Original RGB tile patches keyed by their metatile IDs.</summary>
public static class ShutterArtwork
{
    public const int Size = 16;

    public static IReadOnlyDictionary<byte, byte[]> Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSH\x01"u8))
            throw new InvalidDataException("Incorrect original shutter artwork header.");
        var count = reader.ReadByte();
        var result = new Dictionary<byte, byte[]>(count);
        for (var index = 0; index < count; index++)
        {
            var tile = reader.ReadByte();
            var pixels = reader.ReadBytes(Size * Size * 3);
            if (pixels.Length != Size * Size * 3 || !result.TryAdd(tile, pixels))
                throw new InvalidDataException("Invalid shutter tile artwork.");
        }
        if (result.Count == 0 || source.ReadByte() != -1)
            throw new InvalidDataException("Missing or trailing shutter artwork.");
        return result;
    }
}
