
namespace Oracles;

/// <summary>Combines tile and collision profile with the breaking source before applying a replacement.</summary>
public sealed class BreakableTileDatabase
{
    public string AssetRoot { get; }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<BreakableTileDatabase>> Packs = new(StringComparer.Ordinal);
    internal static BreakableTileDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<BreakableTileDatabase>(() => new BreakableTileDatabase(root))).Value;

    // constants/common/tileIndices.s: TILEINDEX_SIGN
    private const byte SignTile = 0xf2;
    public const int SourceBracelet = 0x00;
    public const int SourceSwordLevel1 = 0x01;
    public const int SourceSwordLevel2 = 0x02;
    public const int SourceExpertsRing = 0x03;
    public const int SourceBomb = 0x04;
    public const int SourceLanded = 0x05;
    public const int SourceShovel = 0x06;
    public const int SourceSwitchHook = 0x08;
    public const int SourceEmberSeed = 0x0c;
    public const int SourceRickyPunch = 0x0f;
    public const int SourceRickyLanded = 0x10;
    public const int SourceMooshButtstomp = 0x11;
    public const int SourceCompanionMovement = 0x13;

    private readonly Dictionary<int, BreakableTileRecord> _records = new();

    public BreakableTileDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/breakable_tiles.tsv",
            new GeneratedTableSchema(
                "breakable tiles",
                GeneratedTableKeySemantics.Unique,
                [
                    "active-collisions", "tile", "mode", "source-mask", "drop",
                    "effect", "replacement", "room-flag-action", "gasha-maturity"
                ],
                ["active-collisions", "tile"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            int activeCollisions = row.Decimal(0, 0, 0xff);
            int tile = row.HexByte(1);
            BreakableTileRecord record = new BreakableTileRecord(
                activeCollisions,
                tile,
                row.HexByte(2),
                row.HexInt(3),
                row.HexByte(4),
                row.HexByte(5),
                row.HexByte(6),
                row.HexByte(7),
                row.UnsignedDecimal(8));
            _records.Add((activeCollisions << 8) | tile, record);
        }
    }

    public bool TryGet(int activeCollisions, int tile, out BreakableTileRecord record) =>
        _records.TryGetValue((activeCollisions << 8) | tile, out record);

    /// <summary>
    /// Executes bank6.tryToBreakTile_body's shared lookup, replacement, and
    /// persistent-state transaction. Callers retain only their source-specific
    /// interaction or debris creation.
    /// </summary>
    public BreakableTileBreakStatus TryBreak(
        OracleRoomData room,
        int source,
        Vector2 point,
        OracleSaveData? saveData,
        int group,
        Func<long> animationTick,
        Func<Vector2I, int?>? linkedRoomNeighbor,
        out BreakableTileBreak result)
    {
        byte tile = room.GetMetatile(point);
        if (!TryGet(room.ActiveCollisions, tile, out BreakableTileRecord record) ||
            !record.AllowsSource(source))
        {
            result = default;
            return BreakableTileBreakStatus.NotBreakable;
        }

        int packedPosition = room.GetPackedPosition(point);
        Vector2 tileCenter = new(
            (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
        byte replacement = record.ReplacementFor(room, tileCenter);
        bool changed = record.Replacement == 0 ||
            room.ReplaceMetatile(
                tileCenter, tile, replacement, animationTick());
        if (!changed)
        {
            result = default;
            return BreakableTileBreakStatus.Unchanged;
        }

        // tryToBreakTile_body updates w3RoomLayoutBuffer before setTile.
        // Later covered-tile restoration must observe this live replacement.
        if (record.Replacement != 0)
            room.SetUnderlyingMetatile(tileCenter, replacement);

        if (tile == SignTile)
            (saveData ?? throw new InvalidOperationException("Breaking TILEINDEX_SIGN $f2 requires live save state."))
                .RecordSignDestroyed();

        record.ApplyPersistentEffects(
            saveData, group, room.Id, linkedRoomNeighbor);
        result = new BreakableTileBreak(
            record, tile, packedPosition, tileCenter, replacement);
        return BreakableTileBreakStatus.Broken;
    }
}

/// <summary>
/// Distinguishes an unrecognized tile from a recognized break attempt that left the layout unchanged.
/// </summary>
public enum BreakableTileBreakStatus
{
    NotBreakable,
    Unchanged,
    Broken
}

/// <summary>Retains the original tile and packed position for effects after replacement.</summary>
public readonly record struct BreakableTileBreak(
    BreakableTileRecord Record,
    byte FormerTile,
    int PackedPosition,
    Vector2 TileCenter,
    byte Replacement)
{
    /// <summary>
    /// Applies the solve sound and breakable drop selected inside
    /// tryToBreakTile_body, before the caller creates its source-specific
    /// break interaction.
    /// </summary>
    public void ApplyCommonEffects(
        Action<int> playSound,
        Action<int, Vector2> spawnDrop,
        OracleRuntimeState? memory = null)
    {
        if ((Record.Effect & 0x40) != 0)
            playSound(SoundId.SndSolvePuzzle);
        // breakableTiles.s consumes the marked position before deciding the
        // drop. The caller still creates debris and completes the dig.
        if (memory is not null && memory.ReadField("wccaa") == PackedPosition)
            memory.SetField("wccaa", 0xff);
        else if (Record.Drop != 0)
            spawnDrop(Record.Drop, TileCenter);
    }

    // decideItemDropForBrokenTile copies the live Link direction, even
    // when the breaking projectile travels in another direction.
    internal static int NativeDropAngle(OracleRuntimeState memory) =>
        memory.ReadWramByte(0xd008) * 8;

    internal void ApplyCommonEffects(
        Action<int> playSound,
        Func<int, int?> decideDrop,
        ICollection<RoomEntitySpawn> spawns,
        OracleRuntimeState memory)
    {
        ApplyCommonEffects(
            playSound,
            (drop, position) =>
            {
                if (decideDrop(drop) is int subId)
                    spawns.Add(new ItemDropSpawn(subId, position, NativeDropAngle(memory), AllocatedByGetFreePartSlot: true));
            });
    }
}

/// <summary>A collision profile and tile select a rule. The source mask then admits individual attacks.</summary>
public readonly record struct BreakableTileRecord(int ActiveCollisions, int Tile, int Mode, int SourceMask, int Drop, int Effect, int Replacement, int RoomFlagAction, int GashaMaturity)
{
    /// <summary>The source is a bit index in the rule's mask.</summary>
    public bool AllowsSource(int source) => (SourceMask & (1 << source)) != 0;

    public byte ReplacementFor(OracleRoomData room, Vector2 tilePoint)
    {
        // breakableTiles.s selects diamond/pots by collision set in Ages;
        // Seasons selects moving pots by active group instead.
        bool ages = OracleAssetPack.GameFor(room.AssetRoot) == OracleGame.Ages;
        bool useUnderlyingLayout = ages
            ? Tile == 0xdb || Tile == 0x10 && room.ActiveCollisions is 1 or 2
            : Tile == 0x10 && room.Group >= 3;
        if (useUnderlyingLayout)
        {
            byte original = room.GetUnderlyingMetatile(tilePoint);
            byte collision = room.GetCollision(original);
            if (collision == 0 || collision >= 0x10)
                return original;
        }

        return (byte)Replacement;
    }

    public void ApplyPersistentEffects(OracleSaveData? saveData, int group, int room, Func<Vector2I, int?>? linkedRoomNeighbor = null)
    {
        if ((Effect & 0x80) == 0)
            return;
        if (saveData is null)
        {
            throw new InvalidOperationException($"Breakable tile ${Tile:x2} requires live room-flag state.");
        }

        if (GashaMaturity != 0)
            saveData.AddGashaMaturity(GashaMaturity);
        if (RoomFlagAction == 0xff)
            return;
        int linkKind = RoomFlagAction & 0xc0;
        if (linkKind == 0)
        {
            saveData.SetRoomFlag(group, room, (byte)(1 << (RoomFlagAction & 0x0f)));
            return;
        }

        if (linkKind is not (0x40 or 0x80))
        {
            throw new InvalidOperationException($"Breakable tile ${Tile:x2} uses invalid linked room-flag " + $"action ${RoomFlagAction:x2}.");
        }

        int directionCode = RoomFlagAction & 0x0f;
        (Vector2I direction, byte roomFlag, byte oppositeRoomFlag) = directionCode switch
        {
            0x00 => (Vector2I.Up, (byte)0x01, (byte)0x04),
            0x04 => (Vector2I.Right, (byte)0x02, (byte)0x08),
            0x08 => (Vector2I.Down, (byte)0x04, (byte)0x01),
            0x0c => (Vector2I.Left, (byte)0x08, (byte)0x02),
            _ => throw new InvalidOperationException($"Breakable tile ${Tile:x2} uses invalid linked direction " + $"${directionCode:x2}.")};
        if (linkKind == 0x40 && direction.Y != 0)
        {
            throw new InvalidOperationException($"Indoor linked breakable tile ${Tile:x2} uses unsupported " + $"vertical action ${RoomFlagAction:x2}.");
        }

        int neighbor = linkedRoomNeighbor?.Invoke(direction) ?? throw new InvalidOperationException($"Breakable tile ${Tile:x2} in room {group:x1}:{room:x2} " + $"requires a linked-room neighbor for action ${RoomFlagAction:x2}.");
        saveData.SetRoomFlag(group, room, roomFlag);
        saveData.SetRoomFlag(group, neighbor, oppositeRoomFlag);
    }
}
