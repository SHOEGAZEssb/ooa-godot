namespace Oracle.Core;

/// <summary>Publication points at which the original heart-piece textbox changes gameplay state.</summary>
public sealed class HeartPieceAwardTiming
{
    private readonly ushort[] _publications;
    private HeartPieceAwardTiming(ushort[] publications) => _publications = publications;

    internal int FinalEffect(int ordinal) => _publications[ordinal == 4 ? 4 : ordinal - 1];
    internal int Rollover => _publications[3];

    public static HeartPieceAwardTiming Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORHC\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid heart-piece award timing header.");
        var updates = Enumerable.Range(0, 5).Select(_ => reader.ReadUInt16()).ToArray();
        if (source.ReadByte() >= 0 || updates.Any(value => value is 0 or >= 4096) || updates[3] >= updates[4])
            throw new InvalidDataException("Invalid heart-piece award timing.");
        return new(updates);
    }
}
