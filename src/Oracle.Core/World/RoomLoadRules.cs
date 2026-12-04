namespace Oracle.Core;

public enum RoomLoadConditionKind : byte { RoomFlag, StoryFlag, UnlinkedGame }

/// <summary>A native room-load decision driven by progression or the game mode.</summary>
public readonly record struct RoomLoadCondition(RoomLoadConditionKind Kind, LayoutAddress Room, byte Flag)
{
    internal bool IsSet(Func<LayoutAddress, byte> roomFlags, Func<byte, bool> storyFlags, bool linked)
        => Kind switch
        {
            RoomLoadConditionKind.RoomFlag => (roomFlags(Room) & Flag) == Flag,
            RoomLoadConditionKind.StoryFlag => storyFlags(Flag),
            RoomLoadConditionKind.UnlinkedGame => !linked,
            _ => false,
        };
}

/// <summary>Four-way selection is represented by paired normal and layout-swapped tilesets.</summary>
public readonly record struct RoomLoadRule(LayoutAddress Room, RoomLoadCondition Condition,
    TilesetFields? Tileset = null, TilesetFields? SwappedTileset = null, byte Tile = 0, byte Count = 0, byte Replacement = 0);

public sealed class RoomLoadRules
{
    private readonly RoomLoadRule[] _rules;
    public RoomLoadRules(IEnumerable<RoomLoadRule> rules)
    {
        _rules = rules.ToArray();
        if (_rules.Length > 32 || _rules.Any(rule => rule.Room.Group >= 8 ||
            rule.Condition.Kind > RoomLoadConditionKind.UnlinkedGame ||
            (rule.Condition.Kind != RoomLoadConditionKind.UnlinkedGame && rule.Condition.Flag == 0) ||
            (rule.Condition.Kind == RoomLoadConditionKind.RoomFlag && rule.Condition.Room.Group >= 8) ||
            rule.Tileset.HasValue != rule.SwappedTileset.HasValue || (rule.Count != 0) == rule.Tileset.HasValue))
            throw new InvalidDataException("Invalid conditional room-load rules.");
    }

    public uint ActiveMask(LayoutAddress room, Func<LayoutAddress, byte> flags, Func<byte, bool> story, bool linked = false)
    {
        uint mask = 0;
        for (var index = 0; index < _rules.Length; index++)
            if (_rules[index] is { } rule && rule.Room == room && rule.Condition.IsSet(flags, story, linked))
                mask |= 1u << index;
        return mask;
    }

    public RoomTilesetSelection Select(LayoutAddress room, RoomTilesetSelection original, uint mask, bool swapped)
    {
        for (var index = 0; index < _rules.Length; index++)
            if ((mask & (1u << index)) != 0 && _rules[index] is { Tileset: { } normal, SwappedTileset: { } alternate })
            {
                var fields = swapped ? alternate : normal;
                return new(new(fields.LayoutGroup, room.Index), fields, (byte)((fields.DungeonAndCollision >> 4) & 7),
                    (fields.Flags & 8) != 0 ? (byte)(fields.DungeonAndCollision & 15) : (byte)0xff);
            }
        return original;
    }

    public RoomLayout Apply(RoomLayout original, uint mask)
    {
        var result = original;
        for (var index = 0; index < _rules.Length; index++)
            if ((mask & (1u << index)) != 0 && _rules[index] is { Count: > 0 } patch)
                result = result.ReplaceRun(patch.Tile & 15, patch.Tile >> 4, patch.Count, patch.Replacement);
        return result;
    }

    public void Write(Stream destination, Game game)
    {
        using var output = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        output.Write("ORLR\x01"u8);
        output.Write((byte)game);
        output.Write((byte)_rules.Length);
        foreach (var rule in _rules)
        {
            WriteAddress(rule.Room);
            output.Write((byte)rule.Condition.Kind);
            WriteAddress(rule.Condition.Room);
            output.Write(rule.Condition.Flag);
            output.Write(rule.Tileset.HasValue);
            if (rule.Tileset is { } normal && rule.SwappedTileset is { } swapped)
            {
                normal.Write(output);
                swapped.Write(output);
            }
            else
            {
                output.Write(rule.Tile);
                output.Write(rule.Count);
                output.Write(rule.Replacement);
            }
        }

        void WriteAddress(LayoutAddress address)
        {
            output.Write(address.Group);
            output.Write(address.Index);
        }
    }

    public static RoomLoadRules Read(Stream source, Game game)
    {
        using var input = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!input.ReadBytes(5).AsSpan().SequenceEqual("ORLR\x01"u8) || input.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid conditional room-load pack.");
        var rules = new RoomLoadRule[input.ReadByte()];
        for (var index = 0; index < rules.Length; index++)
        {
            var room = ReadAddress();
            var condition = new RoomLoadCondition((RoomLoadConditionKind)input.ReadByte(), ReadAddress(), input.ReadByte());
            rules[index] = input.ReadBoolean()
                ? new(room, condition, TilesetFields.Decode(input.ReadBytes(8)), TilesetFields.Decode(input.ReadBytes(8)))
                : new(room, condition, Tile: input.ReadByte(), Count: input.ReadByte(), Replacement: input.ReadByte());
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes following conditional room-load rules.");
        return new(rules);

        LayoutAddress ReadAddress() => new(input.ReadByte(), input.ReadByte());
    }
}
