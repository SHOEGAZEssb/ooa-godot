namespace Oracle.Core;

/// <summary>Native companion placements resolved from a room's spawner objects.</summary>
public sealed class CompanionPresets
{
    private readonly byte _interaction;
    private readonly byte[] _rows;

    private CompanionPresets(byte interaction, byte[] rows) => (_interaction, _rows) = (interaction, rows);

    public static CompanionPresets Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORCJ\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("This companion preset table is for a different game.");
        var interaction = reader.ReadByte();
        var rows = reader.ReadBytes(24);
        if (rows.Length != 24 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid companion preset table.");
        return new(interaction, rows);
    }

    /// <summary>Find the imported placement for a companion whose story state allows this spawner.</summary>
    public WalkingPosition? Find(IEnumerable<RoomObjectRecord> records, byte companion, Func<byte, bool> allows)
    {
        foreach (var record in records)
        {
            if (record is not { Kind: RoomObjectKind.Interaction } || record.Id != _interaction ||
                record.Subtype >= _rows.Length / 4 || !allows(record.Subtype))
                continue;
            var index = record.Subtype * 4;
            if (_rows[index] == companion)
                return new((ushort)(_rows[index + 2] << 8), (ushort)(_rows[index + 1] << 8));
        }
        return null;
    }
}
