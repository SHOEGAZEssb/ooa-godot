namespace Oracle.Core;

/// <summary>A native chest table row and its resolved item presentation.</summary>
public readonly record struct ChestPlacement(byte Tile, byte Treasure, byte Subtype, byte Presentation, byte Parameter, byte Text, byte Graphics)
{
    public const byte SmallKey = 0x30;
    public bool CanAwardDungeonKey => Treasure == SmallKey && ((Presentation >> 4) & 7) == 3;
}

/// <summary>Original room-tile probe used by Link's adjacent interactions.</summary>
public static class AdjacentTile
{
    internal static byte InFront(WalkingPosition position, byte facing)
    {
        var (dx, dy) = facing switch
        {
            0 => (0, -4), 1 => (7, 0), 2 => (0, 8), 3 => (-8, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(facing))
        };
        return (byte)((((position.Y >> 8) + dy) & 0xf0) | ((((position.X >> 8) + dx) >> 4) & 15));
    }
}

/// <summary>Original interaction and tile publication, independent of how a chest rewards Link.</summary>
public static class ChestContact
{
    public static bool TryOpen(RoomTileState tiles, byte tile, WalkingPosition position, byte facing, byte walls, bool aPressed)
    {
        if (!aPressed || facing != 0 || (walls & 0xc0) != 0xc0 || AdjacentTile.InFront(position, facing) != tile ||
            tiles.MetatileOr(tile, 0) != TreasureChest.ClosedMetatile)
            return false;
        OpenTile(tiles, tile);
        return true;
    }

    public static void OpenTile(RoomTileState tiles, byte tile) => tiles.Replace(tile, TreasureChest.OpenMetatile, 15);
}

/// <summary>Shared ordinary chest opening. The caller supplies the room tile map and treasure award handler.</summary>
public sealed class TreasureChest(RoomTileState tiles, ChestPlacement placement, Action<ChestPlacement> award)
{
    public const byte ClosedMetatile = 0xf1;
    public const byte OpenMetatile = 0xf0;

    private int _age = -1;
    public ChestPlacement Placement => placement;
    public bool IsOpen => tiles.MetatileOr(placement.Tile, 0) == OpenMetatile;
    public bool BlocksControl => _age >= 0;
    public bool TextRequested => _age == 33;

    public WalkingPosition? DisplayPosition => _age < 1 ? null : new(
        (ushort)(((placement.Tile & 15) * 16 + 8) << 8),
        (ushort)(((placement.Tile & 0xf0) << 8) - (_age - 1) * 0x40));

    /// <summary>Open only a currently present, unopened chest with a new A press from below.</summary>
    public bool TryOpen(WalkingPosition position, byte facing, byte walls, bool aPressed)
    {
        if (!ChestContact.TryOpen(tiles, placement.Tile, position, facing, walls, aPressed))
            return false;
        _age = 0;
        return true;
    }

    /// <summary>Advance the native one-update initialization and 32-update rise, then award once.</summary>
    public void Tick()
    {
        if (_age is >= 0 and < 33 && ++_age == 33)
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

    public bool TrySpend(byte dungeon)
    {
        var keys = Count(dungeon);
        if (keys == 0)
            return false;
        _counts[dungeon] = (byte)(keys - 1);
        return true;
    }
}
