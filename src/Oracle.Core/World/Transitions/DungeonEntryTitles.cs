namespace Oracle.Core;

/// <summary>Dungeon-name text IDs selected by the native entrance interaction.</summary>
public sealed class DungeonEntryTitles
{
    private readonly ushort[] _text;

    public DungeonEntryTitles(IEnumerable<ushort> text)
    {
        _text = text.ToArray();
        if (_text.Length != 16 || _text.Any(line => line == 0))
            throw new InvalidDataException("A dungeon title catalog needs sixteen nonempty messages.");
    }

    public DungeonTitlePlacement? Find(byte dungeon, IEnumerable<RoomObjectRecord> objects)
    {
        if (dungeon >= _text.Length)
            return null;
        foreach (var actor in objects)
            if (actor is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x12, Subtype: 0 })
                return new(new((ushort)(actor.X << 8), (ushort)(actor.Y << 8)), _text[dungeon]);
        return null;
    }

    public void Write(Stream destination, Game game)
    {
        using var output = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        output.Write("ORDN\x01"u8);
        output.Write((byte)game);
        foreach (var line in _text)
            output.Write(line);
    }

    public static DungeonEntryTitles Read(Stream source, Game game)
    {
        using var input = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!input.ReadBytes(5).AsSpan().SequenceEqual("ORDN\x01"u8) || input.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid dungeon entry title catalog.");
        var lines = new ushort[16];
        for (var index = 0; index < lines.Length; index++)
            lines[index] = input.ReadUInt16();
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes following dungeon entry titles.");
        return new(lines);
    }
}

public readonly record struct DungeonTitlePlacement(WalkingPosition Position, ushort Text);
public sealed record DungeonTitleAdmission(DungeonTitlePlacement Placement, NativeTextbox Box);
