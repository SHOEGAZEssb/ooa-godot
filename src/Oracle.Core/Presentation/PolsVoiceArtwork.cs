namespace Oracle.Core;

/// <summary>Native airborne and landed poses for the ordinary Pols Voice.</summary>
public static class PolsVoiceArtwork
{
    public const int Size = 24;

    public static byte[][] Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORPV\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Pols Voice artwork.");
        var poses = new byte[2][];
        for (var pose = 0; pose < poses.Length; pose++)
        {
            poses[pose] = new byte[Size * Size * 4];
            source.ReadExactly(poses[pose]);
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing Pols Voice artwork.");
        return poses;
    }
}
