namespace Oracle.Core;

/// <summary>Four CGB poses and an independent original Gel motion trace.</summary>
public sealed record GelArtwork(byte[][] Poses, byte[] Trace)
{
    public const int Size = 24;
    public const int FrameCount = 512;
    public const int SampleSize = 13;
    public const int FrameSize = 2 + 3 * SampleSize;

    public static GelArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(6).AsSpan().SequenceEqual(new byte[] { 0x4f, 0x52, 0x47, 0x45, 1, 4 }))
            throw new InvalidDataException("Incorrect original Gel pack.");
        var poses = new byte[4][];
        for (var index = 0; index < poses.Length; index++)
            poses[index] = Read(Size * Size * 4);
        var trace = Read(FrameCount * FrameSize);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the original Gel trace.");
        return new(poses, trace);

        byte[] Read(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated original Gel pack.");
        }
    }
}
