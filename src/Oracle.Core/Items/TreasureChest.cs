namespace Oracle.Core;

public enum DungeonReward : byte { SmallKey = 0x30, BossKey, Compass, Map }

/// <summary>Permanent movement upgrades, using the native treasure IDs.</summary>
public enum MovementTreasure : byte { Flippers = 0x2e, MermaidSuit = 0x4a }

/// <summary>A native chest table row and its resolved item presentation.</summary>
public readonly record struct ChestPlacement(byte Tile, byte Treasure, byte Subtype, byte Presentation, byte Parameter, byte Text, byte Graphics)
{
    public const byte SmallKey = (byte)DungeonReward.SmallKey;
    public const byte DungeonMap = (byte)DungeonReward.Map;
    public int SpawnMode => (Presentation >> 4) & 7;
    public DungeonReward? Reward => ((DungeonReward)Treasure, SpawnMode) switch
    {
        (DungeonReward.SmallKey or DungeonReward.BossKey, 3) or (DungeonReward.Compass or DungeonReward.Map, 6)
            => (DungeonReward)Treasure,
        _ => null,
    };
    public byte GashaSeedCount => (Treasure, SpawnMode) == (0x34, 3) ? Parameter : (byte)0;
    public MovementTreasure? MovementUpgrade => (Treasure, Subtype, SpawnMode) switch
    {
        ((byte)MovementTreasure.MermaidSuit, 0, 3) => MovementTreasure.MermaidSuit,
        _ => null,
    };
    public QuestTreasure? QuestReward => (Treasure, Subtype, SpawnMode) == ((byte)QuestTreasure.MastersPlaque, 0, 3)
        ? QuestTreasure.MastersPlaque : null;
    public bool CanAwardDungeonKey => Reward == DungeonReward.SmallKey;
    public bool CanAwardDungeonMap => Reward == DungeonReward.Map;
    public ushort TextId => (ushort)(0x0400 | Text);
}

/// <summary>Imported chest information and the tile visible before any room scripts run.</summary>
public readonly record struct RoomChestAdmission(ChestPlacement Placement, byte BaseMetatile, byte Dungeon);

/// <summary>Original interaction and tile publication, independent of how a chest rewards Link.</summary>
public static class ChestContact
{
    public static bool TryOpen(RoomTileState tiles, byte tile, WalkingPosition position, byte facing, byte walls, bool aPressed, byte baseTile = 0)
    {
        if (!aPressed || facing != 0 || !AdjacentTile.FacesWall(facing, walls) || AdjacentTile.InFront(position, facing) != tile ||
            tiles.MetatileOr(tile, baseTile) != TreasureChest.ClosedMetatile)
            return false;
        OpenTile(tiles, tile);
        return true;
    }

    public static void OpenTile(RoomTileState tiles, byte tile) => tiles.Replace(tile, TreasureChest.OpenMetatile, 15);
}

/// <summary>Shared ordinary chest opening. The caller supplies the room tile map and treasure award handler.</summary>
public sealed class TreasureChest(RoomTileState tiles, ChestPlacement placement, Action<ChestPlacement> award, byte baseTile = 0)
{
    public const byte ClosedMetatile = 0xf1;
    public const byte OpenMetatile = 0xf0;

    private int _age = -1;
    private WalkingPosition _opener;
    private int GrantUpdate => placement.SpawnMode == 6 ? 16 : 33;
    public ChestPlacement Placement => placement;
    public bool IsOpen => tiles.MetatileOr(placement.Tile, baseTile) == OpenMetatile;
    public bool BlocksControl => _age >= 0;
    public bool TextRequested => _age == GrantUpdate;

    public WalkingPosition? DisplayPosition => placement.SpawnMode == 6
        ? TextRequested ? new((ushort)(_opener.X & 0xff00), (ushort)((_opener.Y & 0xff00) - 0x0e00)) : null
        : _age < 1 ? null : new((ushort)(((placement.Tile & 15) * 16 + 8) << 8),
            (ushort)(((placement.Tile & 0xf0) << 8) - (_age - 1) * 0x40));

    /// <summary>Open only a currently present, unopened chest with a new A press from below.</summary>
    public bool TryOpen(WalkingPosition position, byte facing, byte walls, bool aPressed)
    {
        if (!ChestContact.TryOpen(tiles, placement.Tile, position, facing, walls, aPressed, baseTile))
            return false;
        _age = 0;
        _opener = position;
        return true;
    }

    internal void TickOpeningUpdate()
    {
        // Rising treasure initializes invisibly; overhead treasure includes this update in its delay.
        if (placement.SpawnMode == 6)
            Tick();
    }

    /// <summary>Advance the native acquisition presentation and award once.</summary>
    public void Tick()
    {
        if (_age >= 0 && _age < GrantUpdate && ++_age == GrantUpdate)
            award(placement);
    }

    public void CloseText()
    {
        if (TextRequested)
            _age = -1;
    }

    public void RestoreOpenTile() => ChestContact.OpenTile(tiles, placement.Tile);
}

/// <summary>Small keys belong to a dungeon, rather than a specific chest or puzzle.</summary>
public sealed class DungeonKeys
{
    private readonly Dictionary<byte, byte> _counts = [];
    public byte Count(byte dungeon) => _counts.GetValueOrDefault(dungeon);
    public void Grant(byte dungeon) => _counts[dungeon] = unchecked((byte)(Count(dungeon) + 1));

    internal void Restore(byte dungeon, byte count)
    {
        if (dungeon >= 16)
            throw new InvalidDataException("Invalid saved dungeon key index.");
        if (count == 0)
            _counts.Remove(dungeon);
        else
            _counts[dungeon] = count;
    }

    public bool TrySpend(byte dungeon)
    {
        var keys = Count(dungeon);
        if (keys == 0)
            return false;
        _counts[dungeon] = (byte)(keys - 1);
        return true;
    }
}
