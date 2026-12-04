namespace Oracle.Core;

/// <summary>Two native poses each for the normal and flipped beetle.</summary>
public static class SpikedBeetleArtwork
{
    public const int Size = 24;

    public static byte[][] Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORBE\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid spiked beetle artwork.");
        var poses = new byte[4][];
        for (var pose = 0; pose < poses.Length; pose++)
        {
            poses[pose] = new byte[Size * Size * 4];
            source.ReadExactly(poses[pose]);
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing spiked beetle artwork.");
        return poses;
    }
}
