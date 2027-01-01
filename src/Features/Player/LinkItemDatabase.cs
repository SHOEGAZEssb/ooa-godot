
namespace Oracles;

/// <summary>Binds Link and parent-item graphics, sword geometry and tile data to the selected pack.</summary>
internal sealed class LinkItemDatabase
{
    public string AssetRoot { get; }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<LinkItemDatabase>> Packs = new(StringComparer.Ordinal);
    internal static LinkItemDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<LinkItemDatabase>(() => new LinkItemDatabase(root))).Value;


    private readonly Dictionary<(string Kind, int Variant, int Phase, int Direction),
        LinkGraphicRecord> _graphics = new();
    private readonly Vector2[] _attackPoseOffsets = new Vector2[4];
    private readonly Vector2[] _shovelOffsets = new Vector2[4];
    private readonly Vector2[] _shieldCenterOffsets = new Vector2[4];
    private readonly Vector2[] _shieldCollisionRadii = new Vector2[4];
    private readonly Vector2I[,] _braceletLiftOffsets = new Vector2I[4, 4];
    private readonly Vector2[] _swordTileOffsets = new Vector2[9];
    private readonly int[,] _swordAnimations = new int[4, 4];
    private readonly SwordArc[] _swordArcs = new SwordArc[28];
    private readonly SwordPart[][] _swordOam = new SwordPart[8][];
    private readonly int[] _swordSlashSounds = new int[8];
    private readonly byte[][] _bombableClinkTiles = new byte[6][];
    private readonly byte[][] _silentClinkTiles = new byte[6][];
    private readonly byte[] _parentAnimationFlags = new byte[32];

    internal LinkItemConstants Constants { get; }
    internal ObjectSpriteFrame[] GaleFrames { get; }
    internal ObjectSpriteFrame[] FallFrames { get; }
    internal bool FallReadsLandingTile { get; }
    internal int FallTrampolineTile { get; }
    internal int FallTrampolineGroupMask { get; }
    internal int FallTrampolineGroupValue { get; }
    internal IReadOnlyList<SwordArc> SwordArcs => _swordArcs;

    private LinkItemDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        Constants = LoadConstants(assetRoot + "metadata/link_item_constants.tsv");
        var parentFlags = GeneratedTable.Load(assetRoot + "metadata/parent_item_animation_flags.tsv",
            new GeneratedTableSchema("Parent item animation flags", GeneratedTableKeySemantics.Unique,
                ["item-id", "flags", "source"], ["item-id"], headerRequired: true));
        if (parentFlags.Rows.Count != 32)
            throw new InvalidOperationException("Expected 32 parent-item animation flag records.");
        foreach (var row in parentFlags.Rows)
        {
            int id = row.HexByte(0);
            if (id >= 32) throw row.Invalid(0, "parent item ID $00-$1f");
            _parentAnimationFlags[id] = (byte)row.HexByte(1);
        }
        LoadOffsets(assetRoot + "metadata/link_item_offsets.tsv");
        LoadGraphics(assetRoot + "metadata/link_item_graphics.tsv");
        GaleFrames = LoadLinkFrames(assetRoot + "metadata/link_gale_animation.tsv",8,1);
        FallFrames = LoadLinkFrames(assetRoot + "metadata/link_fall_animation.tsv",3,4);
        var landing = GeneratedTable.Load(assetRoot + "metadata/link_fall_landing.tsv",
            new("native fall landing",GeneratedTableKeySemantics.Ordered,
                ["reads-tile","trampoline-tile","group-mask","group-value","source"],headerRequired:true)).SingleRow();
        FallReadsLandingTile = landing.Boolean01(0);
        FallTrampolineTile = landing.HexByte(1); FallTrampolineGroupMask = landing.HexByte(2); FallTrampolineGroupValue = landing.HexByte(3);
        LoadSwordPresentation(assetRoot + "metadata/sword_presentation.tsv");
        string[] clinkListIds = LoadClinkTiles();
        ValidateCanonicalShape(clinkListIds);
    }

    internal LinkGraphicRecord Graphic(
        string kind,
        int variant,
        int phase,
        int direction)
    {
        if (!_graphics.TryGetValue(
                (kind, variant, phase, direction),
                out LinkGraphicRecord record))
        {
            throw new ArgumentOutOfRangeException(
                nameof(direction),
                $"{AssetRoot}metadata/link_item_graphics.tsv: no native Link graphic for {kind}/{variant}/{phase}/{direction}.");
        }
        return record;
    }

    internal bool ParentAnimationSignalsItemUse(int itemId) =>
        itemId is >= 0 and < 32 && (_parentAnimationFlags[itemId] & 0x80) != 0;

    internal int ParentAnimationPriority(int itemId) => itemId is >= 0 and < 32
        ? (_parentAnimationFlags[itemId] >> 4) & 7
        : throw new ArgumentOutOfRangeException(nameof(itemId));

    internal Vector2 AttackPoseOffset(int direction) =>
        Directional(_attackPoseOffsets, direction);

    internal Vector2 ShovelOffset(int direction) =>
        Directional(_shovelOffsets, direction);

    internal Vector2 ShieldCenterOffset(int direction) =>
        Directional(_shieldCenterOffsets, direction);

    internal Vector2 ShieldCollisionRadius(int direction) =>
        Directional(_shieldCollisionRadii, direction);

    internal Vector2I BraceletLiftOffset(int frame, int direction)
    {
        if (frame is < 0 or >= 4)
            throw new ArgumentOutOfRangeException(nameof(frame));
        if (direction is < 0 or >= 4)
            throw new ArgumentOutOfRangeException(nameof(direction));
        return _braceletLiftOffsets[frame, direction];
    }

    internal Vector2 SwordTileOffset(int direction)
    {
        if (direction is < 0 or >= 9)
            throw new ArgumentOutOfRangeException(nameof(direction));
        return _swordTileOffsets[direction];
    }

    internal int SwordAnimation(int direction, int phase)
    {
        if (direction is < 0 or >= 4)
            throw new ArgumentOutOfRangeException(nameof(direction));
        if (phase is < 0 or >= 4)
            throw new ArgumentOutOfRangeException(nameof(phase));
        return _swordAnimations[direction, phase];
    }

    // postUpdate.s:updateSwingableItemAnimation: shared Cane/Rod selector.
    internal static (int Animation, int Arc) SwingableItemPose(
        ReadOnlySpan<byte> table, int parameter, int direction, string source)
    {
        if (direction is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(direction));
        int index = parameter & 0x1f;
        int arcBase = index < 0x10 ? 0 : 0x10;
        if (index < 0x10) index = direction * 4 + (index >> 1);
        if ((uint)index >= (uint)table.Length)
            throw new NotSupportedException($"{source}: unsupported native swing parameter 0x{parameter:x2}.");
        int value = table[index];
        return (value & 7, (value >> 4) + arcBase);
    }

    internal SwordArc SwordArc(int index) => index is >= 0 and < 28
        ? _swordArcs[index]
        : throw new ArgumentOutOfRangeException(nameof(index));

    internal IReadOnlyList<SwordPart> SwordOam(int animation) =>
        animation is >= 0 and < 8
            ? _swordOam[animation]
            : throw new ArgumentOutOfRangeException(nameof(animation));

    internal int SwordSlashSound(int randomIndex) =>
        randomIndex is >= 0 and < 8
            ? _swordSlashSounds[randomIndex]
            : throw new ArgumentOutOfRangeException(nameof(randomIndex));

    internal int SwingPhase(int frame) =>
        PhaseAt(frame, Constants.SwingPhaseStarts);

    internal int SpinPhase(int frame) =>
        // the final imported row repeats phase 0; the native animation jumps
        // back to its first row while swordParent's counter remains nonzero.
        PhaseAt(frame % Constants.SpinPhaseStarts[^1], Constants.SpinPhaseStarts);

    internal bool IsBombableClinkTile(int collisionSet, byte tile) =>
        Array.IndexOf(
            _bombableClinkTiles[CollisionSet(collisionSet)],
            tile) >= 0;

    internal bool IsSilentClinkTile(int collisionSet, byte tile) =>
        Array.IndexOf(
            _silentClinkTiles[CollisionSet(collisionSet)],
            tile) >= 0;

    private static LinkItemConstants LoadConstants(string path)
    {
        GeneratedTable table = GeneratedTable.Load(
            path,
            new GeneratedTableSchema(
                "Link/item constants",
                GeneratedTableKeySemantics.Unique,
                [
                    "sword-swing-frames", "sword-tile-hit-frame",
                    "sword-restart-frame", "sword-charge-counter",
                    "sword-poke-frames", "sword-spin-frames",
                    "shovel-action-frames", "shovel-dig-frame",
                    "shovel-second-pose-frame", "swing-phase-starts",
                    "spin-phase-starts", "shield-sound",
                    "shield-collision-effect", "shield-link-response",
                    "shield-projectile-response", "projectile-collision-mode",
                    "ring-projectile-collision-mode", "minecart-swing-arc-phases",
                    "minecart-sword-swing-frames", "source"
                ],
                ["source"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        return new LinkItemConstants(
            row.UnsignedDecimal(0),
            row.UnsignedDecimal(1),
            row.UnsignedDecimal(2),
            row.UnsignedDecimal(3),
            row.UnsignedDecimal(4),
            row.UnsignedDecimal(5),
            row.UnsignedDecimal(6),
            row.UnsignedDecimal(7),
            row.UnsignedDecimal(8),
            ParseCsv(row.RequiredString(9)),
            ParseCsv(row.RequiredString(10)),
            row.HexByte(11),
            row.HexByte(12),
            row.HexByte(13),
            row.HexByte(14),
            row.HexByte(15),
            row.HexByte(16),
            ParseCsv(row.RequiredString(17)),
            row.UnsignedDecimal(18),
            row.RequiredString(19));
    }

    private void LoadOffsets(string path)
    {
        GeneratedTable table = GeneratedTable.Load(
            path,
            new GeneratedTableSchema(
                "Link/item offsets",
                GeneratedTableKeySemantics.Unique,
                [
                    "kind", "index", "subindex", "offset-y", "offset-x",
                    "radius-y", "radius-x", "source"
                ],
                ["kind", "index", "subindex"],
                headerRequired: true));
        var expected = new List<(string Kind, int Index, int Subindex)>();
        AddExpected(expected, "attack-pose", 4, 1);
        AddExpected(expected, "shovel-child", 4, 1);
        AddExpected(expected, "shield-collision", 4, 1);
        AddExpected(expected, "bracelet-lift", 4, 4);
        AddExpected(expected, "sword-tile", 9, 1);
        if (table.Rows.Count != expected.Count)
        {
            throw new InvalidOperationException(
                $"Expected {expected.Count} Link/item offset rows, got {table.Rows.Count}.");
        }

        for (int rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            GeneratedTableRow row = table.Rows[rowIndex];
            string kind = row.RequiredString(0);
            int index = row.UnsignedDecimal(1);
            int subindex = row.UnsignedDecimal(2);
            if ((kind, index, subindex) != expected[rowIndex])
                throw row.Invalid(0, $"ordered key {expected[rowIndex]}");
            int y = row.Decimal(3);
            int x = row.Decimal(4);
            int radiusY = row.UnsignedDecimal(5);
            int radiusX = row.UnsignedDecimal(6);
            _ = row.RequiredString(7);

            switch (kind)
            {
                case "attack-pose":
                    _attackPoseOffsets[index] = new Vector2(x, y);
                    break;
                case "shovel-child":
                    _shovelOffsets[index] = new Vector2(x, y);
                    break;
                case "shield-collision":
                    _shieldCenterOffsets[index] = new Vector2(x, y);
                    _shieldCollisionRadii[index] =
                        new Vector2(radiusX, radiusY);
                    break;
                case "bracelet-lift":
                    _braceletLiftOffsets[index, subindex] =
                        new Vector2I(x, y);
                    break;
                case "sword-tile":
                    _swordTileOffsets[index] = new Vector2(x, y);
                    break;
            }
        }
    }

    private void LoadGraphics(string path)
    {
        GeneratedTable table = GeneratedTable.Load(
            path,
            new GeneratedTableSchema(
                "Link item graphics",
                GeneratedTableKeySemantics.Unique,
                [
                    "kind", "variant", "phase", "direction",
                    "graphics-index", "oam-index", "byte-offset", "oam",
                    "source"
                ],
                ["kind", "variant", "phase", "direction"],
                headerRequired: true));
        List<(string Kind, int Variant, int Phase, int Direction)> expected =
            ExpectedGraphicKeys(OracleAssetPack.GameFor(AssetRoot));
        if (table.Rows.Count != expected.Count)
        {
            throw new InvalidOperationException(
                $"Expected {expected.Count} Link item graphics rows, got {table.Rows.Count}.");
        }

        for (int rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            GeneratedTableRow row = table.Rows[rowIndex];
            var key = (
                row.RequiredString(0),
                row.UnsignedDecimal(1),
                row.UnsignedDecimal(2),
                row.UnsignedDecimal(3));
            if (key != expected[rowIndex])
                throw row.Invalid(0, $"ordered key {expected[rowIndex]}");
            var record = new LinkGraphicRecord(
                key.Item1,
                key.Item2,
                key.Item3,
                key.Item4,
                row.HexByte(4),
                row.HexByte(5),
                row.HexWord(6),
                row.RequiredString(7),
                OamMirrorsX(row.RequiredString(7)),
                row.RequiredString(8));
            _graphics.Add(key, record);
        }
    }

    private static ObjectSpriteFrame[] LoadLinkFrames(string path, int count, int graphicStep)
    {
        var table = GeneratedTable.Load(path,
            new GeneratedTableSchema("native Link animation", GeneratedTableKeySemantics.Unique,
                ["index", "duration", "graphics-index", "source-offset", "oam", "source"], ["index"], headerRequired: true));
        if (table.Rows.Count != count) throw new InvalidOperationException($"{path}: expected {count} native Link frames.");
        var frames = new ObjectSpriteFrame[count];
        int firstGraphic = table.Rows[0].HexByte(2);
        for (int index = 0; index < frames.Length; index++)
        {
            var row = table.Rows[index];
            if (row.UnsignedDecimal(0) != index || row.UnsignedDecimal(1) != 4 || row.HexByte(2) != firstGraphic + index * graphicStep)
                throw row.Invalid(0, "ordered native Link frame graphics/durations");
            var parts = row.RequiredString(4).Split(';').Select(value =>
            {
                string[] fields = value.Split(',');
                if (fields.Length != 4 || !int.TryParse(fields[0], out int y) || !int.TryParse(fields[1], out int x) ||
                    !int.TryParse(fields[2], out int tile) || !int.TryParse(fields[3], out int flags))
                    throw row.Invalid(4, "native y,x,source-tile,flags cells");
                return new ObjectSpritePart(y,x,tile,flags);
            }).ToArray();
            frames[index] = new(row.UnsignedDecimal(1),row.HexWord(3),0,parts);
        }
        return frames;
    }

    private void LoadSwordPresentation(string path)
    {
        GeneratedTable table = GeneratedTable.Load(
            path,
            new GeneratedTableSchema(
                "sword presentation",
                GeneratedTableKeySemantics.Unique,
                [
                    "kind", "index", "subindex", "value-a", "value-b",
                    "value-c", "value-d", "source"
                ],
                ["kind", "index", "subindex"],
                headerRequired: true));
        int[] oamPartCounts = [1, 2, 2, 2, 1, 2, 2, 2];
        int expectedCount = 16 + 28 + 8 + oamPartCounts.Sum();
        if (table.Rows.Count != expectedCount)
        {
            throw new InvalidOperationException(
                $"Expected {expectedCount} sword presentation rows, got {table.Rows.Count}.");
        }

        int rowIndex = 0;
        for (int direction = 0; direction < 4; direction++)
        for (int phase = 0; phase < 4; phase++, rowIndex++)
        {
            GeneratedTableRow row = OrderedRow(
                table, rowIndex, "animation", direction, phase);
            _swordAnimations[direction, phase] =
                row.Decimal(3, 0, 7);
            RequireZeroTail(row);
        }
        for (int index = 0; index < 28; index++, rowIndex++)
        {
            GeneratedTableRow row =
                OrderedRow(table, rowIndex, "arc", index, 0);
            _swordArcs[index] = new SwordArc(
                row.UnsignedDecimal(3),
                row.UnsignedDecimal(4),
                row.Decimal(5),
                row.Decimal(6));
            _ = row.RequiredString(7);
        }
        for (int index = 0; index < 8; index++, rowIndex++)
        {
            GeneratedTableRow row =
                OrderedRow(table, rowIndex, "sound", index, 0);
            _swordSlashSounds[index] = row.HexByte(3);
            RequireZeroTail(row);
        }
        for (int animation = 0; animation < 8; animation++)
        {
            var parts = new SwordPart[oamPartCounts[animation]];
            for (int part = 0; part < parts.Length; part++, rowIndex++)
            {
                GeneratedTableRow row =
                    OrderedRow(table, rowIndex, "oam", animation, part);
                int flags = row.HexByte(6);
                if ((flags & ~0x60) != 0)
                    throw row.Invalid(6, "only OAM X/Y flip bits");
                parts[part] = new SwordPart(
                    row.Decimal(3),
                    row.Decimal(4),
                    row.UnsignedDecimal(5),
                    (flags & 0x20) != 0,
                    (flags & 0x40) != 0);
                _ = row.RequiredString(7);
            }
            _swordOam[animation] = parts;
        }
    }

    internal static IReadOnlyList<ClinkTileRecord> ReadClinkRows(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "metadata/sword_clink_tiles.tsv",
            new GeneratedTableSchema(
                "sword clink tiles",
                GeneratedTableKeySemantics.Unique,
                [
                    "collision-set", "kind", "list-id", "order", "tile",
                    "terminal", "source"
                ],
                ["collision-set", "kind", "order"],
                headerRequired: true));
        var records = new List<ClinkTileRecord>(table.Rows.Count);
        int expectedGroup = 0;
        int expectedOrder = 0;
        foreach (GeneratedTableRow row in table.Rows)
        {
            int collisionSet = row.Decimal(0, 0, 5);
            string kind = row.RequiredString(1);
            int kindIndex = kind switch
            {
                "bombable" => 0,
                "silent" => 1,
                _ => throw row.Invalid(1, "bombable or silent")
            };
            int group = collisionSet * 2 + kindIndex;
            if (group != expectedGroup || row.UnsignedDecimal(3) != expectedOrder)
                throw row.Invalid(3, $"ordered group {expectedGroup}, row {expectedOrder}");
            var record = new ClinkTileRecord(
                collisionSet,
                kind,
                row.RequiredString(2),
                expectedOrder,
                (byte)row.HexByte(4),
                row.Boolean01(5),
                row.RequiredString(6));
            records.Add(record);
            if (record.Terminal)
            {
                if (record.Tile != 0)
                    throw row.Invalid(4, "00 for a terminal row");
                expectedGroup++;
                expectedOrder = 0;
            }
            else
            {
                expectedOrder++;
            }
        }
        if (expectedGroup != 12 || expectedOrder != 0)
        {
            throw new InvalidOperationException(
                "Sword clink rows did not contain 12 zero-terminated ordered lists.");
        }

        return records;
    }

    private string[] LoadClinkTiles()
    {
        var records = ReadClinkRows(AssetRoot);
        var clinkListIds = new string[6];
        for (int collisionSet = 0; collisionSet < 6; collisionSet++)
        {
            ClinkTileRecord[] bombable = records.Where(record =>
                record.CollisionSet == collisionSet &&
                record.Kind == "bombable").ToArray();
            ClinkTileRecord[] silent = records.Where(record =>
                record.CollisionSet == collisionSet &&
                record.Kind == "silent").ToArray();
            clinkListIds[collisionSet] = bombable[0].ListId;
            if (silent[0].ListId != clinkListIds[collisionSet] ||
                bombable.Any(record =>
                    record.ListId != clinkListIds[collisionSet]) ||
                silent.Any(record =>
                    record.ListId != clinkListIds[collisionSet]))
            {
                throw new InvalidOperationException(
                    $"Collision set {collisionSet} changed list alias mid-row.");
            }
            _bombableClinkTiles[collisionSet] = bombable
                .Where(record => !record.Terminal)
                .Select(record => record.Tile)
                .ToArray();
            _silentClinkTiles[collisionSet] = silent
                .Where(record => !record.Terminal)
                .Select(record => record.Tile)
                .ToArray();
        }
        return clinkListIds;
    }

    private void ValidateCanonicalShape(string[] clinkListIds)
    {
        if (Constants is not
            {
                SwordSwingFrames: 17,
                MinecartSwordSwingFrames: 14,
                SwordTileHitFrame: 6,
                SwordRestartFrame: 3,
                SwordChargeCounter: 40,
                SwordPokeFrames: 12,
                SwordSpinFrames: 23,
                ShovelActionFrames: 23,
                ShovelDigFrame: 4,
                ShovelSecondPoseFrame: 8,
                ShieldSound: SoundId.SndShield,
                ShieldCollisionEffect: 0x1f,
                ShieldLinkResponse: 0x20,
                ShieldProjectileResponse: 0x34,
                ProjectileCollisionMode: 0x06,
                RingProjectileCollisionMode: 0x07
            } ||
            !Constants.SwingPhaseStarts.SequenceEqual([0, 3, 6, 14]) ||
            !Constants.MinecartSwingArcPhases.SequenceEqual([0, 1, 3, 3]) ||
            !Constants.SpinPhaseStarts.SequenceEqual(
                [0, 3, 5, 8, 10, 13, 15, 18, 20]))
        {
            throw new InvalidOperationException(
                $"Invalid Link/item action boundaries imported from {Constants.Source}.");
        }

        bool ages = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages;
        string[] expectedAliases = ages
            ? ["overworld", "indoors", "indoors", "sidescrolling", "overworld", "indoors"]
            : ["overworld", "subrosia", "makutree", "indoors", "indoors", "sidescrolling"];
        if (!clinkListIds.SequenceEqual(expectedAliases))
        {
            throw new InvalidOperationException(
                $"{AssetRoot}: native collision-mode aliases changed in sword_clink_tiles.tsv.");
        }
        for (int collision = 0; collision < 6; collision++)
        for (int previous = 0; previous < collision; previous++)
            if (clinkListIds[collision] == clinkListIds[previous])
            {
                if (!_bombableClinkTiles[collision].SequenceEqual(_bombableClinkTiles[previous]) ||
                    !_silentClinkTiles[collision].SequenceEqual(_silentClinkTiles[previous]))
                    throw new InvalidOperationException($"{AssetRoot}: aliased clink lists differ at collision set ${collision:x2}.");
                // native table pointers alias identical immutable lists.
                _bombableClinkTiles[collision] = _bombableClinkTiles[previous];
                _silentClinkTiles[collision] = _silentClinkTiles[previous];
            }
    }

    private static GeneratedTableRow OrderedRow(
        GeneratedTable table,
        int rowIndex,
        string kind,
        int index,
        int subindex)
    {
        GeneratedTableRow row = table.Rows[rowIndex];
        if (row.RequiredString(0) != kind ||
            row.UnsignedDecimal(1) != index ||
            row.UnsignedDecimal(2) != subindex)
        {
            throw row.Invalid(0, $"ordered key ({kind}, {index}, {subindex})");
        }
        return row;
    }

    private static void RequireZeroTail(GeneratedTableRow row)
    {
        if (row.UnsignedDecimal(4) != 0 ||
            row.UnsignedDecimal(5) != 0 ||
            row.UnsignedDecimal(6) != 0)
        {
            throw row.Invalid(4, "zero-filled unused fields");
        }
        _ = row.RequiredString(7);
    }

    private static List<(string Kind, int Variant, int Phase, int Direction)>
        ExpectedGraphicKeys(OracleGame game)
    {
        var result =
            new List<(string Kind, int Variant, int Phase, int Direction)>();
        for (int phase = 0; phase < 3; phase++)
        for (int direction = 0; direction < 4; direction++)
            result.Add(("attack", 0, phase, direction));
        if (game == OracleGame.Ages)
        {
            for (int variant = 0; variant < 3; variant++)
            for (int angle = ObjectAngle.Up; angle < 8; angle++)
                result.Add(("shooter", variant, 0, angle));
            for (int phase = 0; phase < 3; phase++)
            for (int direction = 0; direction < 4; direction++)
                result.Add(("underwater-attack", 0, phase, direction));
        }
        for (int phase = 0; phase < 4; phase++)
        for (int direction = 0; direction < 4; direction++)
            result.Add(("minecart-attack", 0, phase, direction));
        for (int phase = 0; phase < 2; phase++)
        for (int direction = 0; direction < 4; direction++)
            result.Add(("shovel", 0, phase, direction));
        for (int pose = 0; pose < 3; pose++)
        for (int direction = 0; direction < 4; direction++)
            result.Add(("bracelet", pose, 0, direction));
        for (int phase = 0; phase < 2; phase++)
        for (int direction = 0; direction < 4; direction++)
            result.Add(("minecart", 0, phase, direction));
        for (int variant = 0; variant < 4; variant++)
        for (int phase = 0; phase < 2; phase++)
        for (int direction = 0; direction < 4; direction++)
            result.Add(("shield", variant, phase, direction));
        if (game == OracleGame.Seasons)
            for (int phase = 0; phase < 3; phase++)
            for (int direction = 0; direction < 4; direction++) result.Add(("cape",0,phase,direction));
        return result;
    }

    private static void AddExpected(
        List<(string Kind, int Index, int Subindex)> result,
        string kind,
        int indexes,
        int subindexes)
    {
        for (int index = 0; index < indexes; index++)
        for (int subindex = 0; subindex < subindexes; subindex++)
            result.Add((kind, index, subindex));
    }

    private static Vector2 Directional(Vector2[] values, int direction) =>
        direction is >= 0 and < 4
            ? values[direction]
            : throw new ArgumentOutOfRangeException(nameof(direction));

    private static int CollisionSet(int collisionSet) =>
        Math.Clamp(collisionSet, 0, 5);

    private static int PhaseAt(int frame, IReadOnlyList<int> starts)
    {
        for (int phase = starts.Count - 1; phase >= 0; phase--)
        {
            if (frame >= starts[phase])
                return phase;
        }
        return 0;
    }

    private static int[] ParseCsv(string value) => value.Split(',')
        .Select(part => int.Parse(part))
        .ToArray();

    private static bool OamMirrorsX(string oam) => oam.Split(';')
        .Select(part => part.Split(','))
        .All(part => (int.Parse(part[3]) & 0x20) != 0);
}

internal readonly record struct LinkItemConstants(
    int SwordSwingFrames,
    int SwordTileHitFrame,
    int SwordRestartFrame,
    int SwordChargeCounter,
    int SwordPokeFrames,
    int SwordSpinFrames,
    int ShovelActionFrames,
    int ShovelDigFrame,
    int ShovelSecondPoseFrame,
    int[] SwingPhaseStarts,
    int[] SpinPhaseStarts,
    int ShieldSound,
    int ShieldCollisionEffect,
    int ShieldLinkResponse,
    int ShieldProjectileResponse,
    int ProjectileCollisionMode,
    int RingProjectileCollisionMode,
    int[] MinecartSwingArcPhases,
    int MinecartSwordSwingFrames,
    string Source);

internal readonly record struct LinkGraphicRecord(
    string Kind,
    int Variant,
    int Phase,
    int Direction,
    int GraphicsIndex,
    int OamIndex,
    int ByteOffset,
    string Oam,
    bool MirrorX,
    string Source);

internal readonly record struct ClinkTileRecord(
    int CollisionSet,
    string Kind,
    string ListId,
    int Order,
    byte Tile,
    bool Terminal,
    string Source);
