namespace Oracle.Core;

/// <summary>Generated PPU artwork and validation inputs for the first past Maku Road shutter.</summary>
public sealed record ShutterCapture(byte[][] Patches, byte[] Block, byte[] Trace)
{
    public const byte Room = 0x0c;
    public const int RecordSize = 11;
    public const int FrameCount = 250;

    public static ShutterCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(8).AsSpan().SequenceEqual(new byte[] { 0x4f, 0x52, 0x47, 0x57, 1, 4, Room, FrameCount }))
            throw new InvalidDataException("Incorrect original Maku Road shutter capture.");
        var patches = new[] { Read(16 * 16 * 3), Read(16 * 16 * 3), Read(16 * 16 * 3) };
        var sprite = Read(24 * 24 * 4);
        var trace = Read(FrameCount * RecordSize);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the original shutter trace.");
        return new ShutterCapture(patches, sprite, trace);

        byte[] Read(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated original shutter capture.");
        }
    }
}
