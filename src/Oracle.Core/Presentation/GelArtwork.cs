namespace Oracle.Core;

/// <summary>Original CGB Gel poses and independent motion, attachment, and sword defeat traces.</summary>
public sealed record GelArtwork(byte[][] Poses, byte[] Trace, byte[] AttachmentTrace, byte[] DefeatTrace)
{
    public const int Size = 24;
    public const int FrameCount = 512;
    public const int SampleSize = 13;
    public const int AttachmentFrames = 160;
    public const int AttachmentSampleSize = 26;
    public const int DefeatFrames = 60;
    public const int DefeatSampleSize = 17;
    public const int FrameSize = 2 + 3 * SampleSize;

    public static GelArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(6).AsSpan().SequenceEqual(new byte[] { 0x4f, 0x52, 0x47, 0x45, 3, 8 }))
            throw new InvalidDataException("Incorrect original Gel pack.");
        var poses = new byte[8][];
        for (var index = 0; index < poses.Length; index++)
            poses[index] = Read(Size * Size * 4);
        var trace = Read(FrameCount * FrameSize);
        var attachment = Read(3 * AttachmentFrames * AttachmentSampleSize);
        var defeat = Read(DefeatFrames * DefeatSampleSize);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the original Gel trace.");
        return new(poses, trace, attachment, defeat);

        byte[] Read(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated original Gel pack.");
        }
    }
}
