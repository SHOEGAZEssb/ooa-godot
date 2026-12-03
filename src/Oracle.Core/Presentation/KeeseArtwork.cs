namespace Oracle.Core;

/// <summary>Original PPU poses for the common Keese, plus a native room trace for validation.</summary>
public sealed record KeeseArtwork(byte[][] Poses, byte[] Trace, BodyContact Contact, byte[] DefeatTrace)
{
    public const int Size = 24;
    public const int Frames = 650;

    public static KeeseArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(7).AsSpan().SequenceEqual(new byte[] { 0x4f, 0x52, 0x4b, 0x45, 3, 4, 0x0a }))
            throw new InvalidDataException("Incorrect original Keese proof.");
        var hit = Read(5);
        var poses = new[] { Read(Size * Size * 4), Read(Size * Size * 4) };
        var trace = Read(Frames * 29);
        var defeat = Read(60 * 11);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Keese trace.");
        return new KeeseArtwork(poses, trace, new BodyContact(hit[0], hit[1], hit[2], hit[3], hit[4]), defeat);

        byte[] Read(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated original Keese proof.");
        }
    }
}
