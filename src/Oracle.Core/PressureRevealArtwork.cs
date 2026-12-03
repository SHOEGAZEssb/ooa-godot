namespace Oracle.Core;

/// <summary>Original pressed switch and revealed tile pixels, followed by a native route trace.</summary>
public sealed record PressureRevealArtwork(byte[] Switch, byte[] RevealedTile, byte[] Trace, byte[] ChestRoute)
{
    public const int Frames = 576;
    public const int RecordSize = 28;
    public const int ChestFrames = 802;
    public const int ChestRecordSize = 10;
    public static PressureRevealArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORPC\x03"u8))
            throw new InvalidDataException("Incorrect pressure reveal capture.");
        var pressed = Read(16 * 16 * 3);
        var revealed = Read(16 * 16 * 3);
        var trace = Read(Frames * RecordSize);
        var chestRoute = Read(ChestFrames * ChestRecordSize);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Trailing pressure reveal capture bytes.");
        return new(pressed, revealed, trace, chestRoute);

        byte[] Read(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated pressure reveal capture.");
        }
    }
}
