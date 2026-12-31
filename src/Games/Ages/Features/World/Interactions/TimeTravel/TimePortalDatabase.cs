
namespace Oracles;

/// <summary>Binds Ages portal placements and temporary visuals to their imported animation data.</summary>
public sealed class TimePortalDatabase
{

    private readonly Lookup<int, PortalRecord> _byRoom = new();
    private readonly Lookup<int, PortalRevealRecord> _revealsByRoom = new();
    internal IReadOnlyList<PortalRevealRecord> GetRoomReveals(int group, int room) =>
        _revealsByRoom.ValuesOrEmpty(MakeKey(group, room));
    public TemporaryPortalVisualRecord TemporaryVisual { get; }
    internal IReadOnlyDictionary<byte, byte> EntryTileReplacements { get; }
    internal IReadOnlyDictionary<byte, byte> ReturnTileReplacements { get; }

    public TimePortalDatabase()
    {
        GeneratedTable reveals = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "objects/portal_reveals.tsv",
            new GeneratedTableSchema(
                "portal reveals", GeneratedTableKeySemantics.Grouped,
                ["group", "room", "order", "subid", "y", "x", "room-flag", "source"],
                ["group", "room"], headerRequired: true));
        foreach (GeneratedTableRow row in reveals.Rows)
        {
            var record = new PortalRevealRecord(
                row.Decimal(0, 0, 7), row.HexByte(1), row.UnsignedDecimal(2),
                row.HexByte(3), row.HexByte(4), row.HexByte(5),
                (byte)row.HexByte(6), row.RequiredString(7));
            if (record.SubId is not (0x03 or 0x04) ||
                record.RoomFlag != (record.SubId == 0x03 ? 0x02 : 0x04))
                throw new InvalidOperationException($"{record.Source}: invalid $dc:${record.SubId:x2} portal reveal flag ${record.RoomFlag:x2}.");
            var records = _revealsByRoom.GetOrAdd(MakeKey(record.Group, record.Room));
            if (records.Count != 0 && records[^1].Order >= record.Order)
                throw new InvalidOperationException($"{record.Source}: portal reveals are not in source object order.");
            records.Add(record);
        }

        GeneratedTable table = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "objects/timePortals.tsv",
            new GeneratedTableSchema(
                "time portals",
                GeneratedTableKeySemantics.Grouped,
                [
                    "group", "room", "subid", "y", "x", "sprite",
                    "tile-base", "palette", "loop-start", "animation", "collision-radius", "oam-flags", "animation-cursors"
                ],
                ["group", "room"],
                headerRequired: true));
        int count = 0;
        foreach (GeneratedTableRow row in table.Rows)
        {
            PortalRecord record = new PortalRecord(
                row.Decimal(0, 0, 7),
                row.HexByte(1),
                row.HexByte(2),
                row.HexByte(3),
                row.HexByte(4),
                row.RequiredString(5),
                row.UnsignedDecimal(6),
                row.UnsignedDecimal(7),
                row.UnsignedDecimal(8),
                row.RequiredString(9), row.UnsignedDecimal(10), row.HexByte(11),
                ReadAnimationCursors(row, 12, 9));
            _byRoom.Add(MakeKey(record.Group, record.Room), record);
            count++;
        }

        if (count != 21)
            throw new InvalidOperationException($"Expected 21 time-portal spawners, loaded {count}.");

        GeneratedTableRow temporary = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "objects/temporaryTimePortal.tsv",
            new GeneratedTableSchema(
                "temporary time portal",
                GeneratedTableKeySemantics.Ordered,
                [
                    "sprite", "tile-base", "palette", "collision-radius",
                    "animation", "entry-tile-replacements",
                    "return-tile-replacements", "oam-flags", "animation-cursors"
                ],
                headerRequired: true)).SingleRow();
        TemporaryVisual = new TemporaryPortalVisualRecord(
            temporary.RequiredString(0),
            temporary.UnsignedDecimal(1),
            temporary.UnsignedDecimal(2),
            temporary.UnsignedDecimal(3),
            temporary.RequiredString(4), temporary.HexByte(7),
            ReadAnimationCursors(temporary, 8, 4));
        EntryTileReplacements = ParseTileReplacements(
            temporary.RequiredString(5), "time-warp entry");
        ReturnTileReplacements = ParseTileReplacements(
            temporary.RequiredString(6), "time-warp return");
        if (TemporaryVisual is not
            {
                SpriteName: "spr_common_sprites",
                TileBase: 0x4a,
                Palette: 1,
                CollisionRadius: 3
            } ||
            !TileReplacementsMatch(
                EntryTileReplacements,
                [(0xc5, 0x3a), (0xc8, 0x3a), (0x04, 0x3a)]) ||
            !TileReplacementsMatch(
                ReturnTileReplacements,
                [
                    (0xc0, 0x3a), (0xc3, 0x3a), (0xc5, 0x3a),
                    (0xc8, 0x3a), (0xce, 0x3a), (0xdb, 0x3a),
                    (0xf2, 0x3a), (0xcd, 0x3a), (0x04, 0x3a)
                ]))
        {
            throw new InvalidOperationException(
                "INTERAC_TIMEPORTAL $de visual or time-warp tile contract changed.");
        }
    }

    public IReadOnlyList<PortalRecord> GetRoomPortals(int group, int room) =>
        _byRoom.ValuesOrEmpty(MakeKey(group, room));

    internal bool ApplyEntryTileReplacement(
        OracleRoomData room,
        int packedPosition,
        long animationTick) =>
        ApplyTileReplacement(
            room, packedPosition, EntryTileReplacements, animationTick);

    internal bool ApplyReturnTileReplacement(
        OracleRoomData room,
        int packedPosition,
        long animationTick) =>
        ApplyTileReplacement(
            room, packedPosition, ReturnTileReplacements, animationTick);

    private static bool ApplyTileReplacement(
        OracleRoomData room,
        int packedPosition,
        IReadOnlyDictionary<byte, byte> replacements,
        long animationTick)
    {
        Vector2 point = new(
            (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
        byte tile = room.GetMetatile(point);
        return replacements.TryGetValue(tile, out byte replacement) &&
            room.ReplaceMetatile(point, tile, replacement, animationTick);
    }

    private static IReadOnlyDictionary<byte, byte> ParseTileReplacements(
        string encoded,
        string label)
    {
        var result = new Dictionary<byte, byte>();
        foreach (string pair in encoded.Split(
            ',', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = pair.Split(':');
            if (fields.Length != 2 ||
                !byte.TryParse(
                    fields[0],
                    System.Globalization.NumberStyles.HexNumber,
                    null,
                    out byte source) ||
                !byte.TryParse(
                    fields[1],
                    System.Globalization.NumberStyles.HexNumber,
                    null,
                    out byte replacement) ||
                !result.TryAdd(source, replacement))
            {
                throw new InvalidOperationException(
                    $"Malformed {label} tile replacement '{pair}'.");
            }
        }
        return result;
    }

    private static bool TileReplacementsMatch(
        IReadOnlyDictionary<byte, byte> actual,
        ReadOnlySpan<(byte Source, byte Replacement)> expected)
    {
        if (actual.Count != expected.Length)
            return false;
        foreach ((byte source, byte replacement) in expected)
        {
            if (!actual.TryGetValue(source, out byte actualReplacement) ||
                actualReplacement != replacement)
            {
                return false;
            }
        }
        return true;
    }

    private static int[] ReadAnimationCursors(GeneratedTableRow row, int field, int animation)
    {
        string[] encoded = row.RequiredString(field).Split(',');
        int count = OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(animation)).Frames.Length;
        if (encoded.Length != count)
            throw row.Invalid(field, "one native animation cursor per source frame");
        return encoded.Select(cursor => int.TryParse(cursor, System.Globalization.NumberStyles.HexNumber,
            null, out var address) && address is >= 0x4000 and <= 0x7fff
            ? address : throw row.Invalid(field, "native banked animation cursor")).ToArray();
    }

    private static int MakeKey(int group, int room) => (group << 8) | room;
}

/// <summary>LoopStart identifies the repeating portion of the placed portal's animation.</summary>
public readonly record struct PortalRecord(int Group, int Room, int SubId, int Y, int X, string SpriteName, int TileBase, int Palette, int LoopStart, string Animation, int CollisionRadius, int InitialOamFlags, IReadOnlyList<int> AnimationCursors);

/// <summary>Supplies contact and animation data for a portal with no permanent placement.</summary>
public readonly record struct TemporaryPortalVisualRecord(
    string SpriteName,
    int TileBase,
    int Palette,
    int CollisionRadius,
    string Animation,
    int InitialOamFlags,
    IReadOnlyList<int> AnimationCursors);
