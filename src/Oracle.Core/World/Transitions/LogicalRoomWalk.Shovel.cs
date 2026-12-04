namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private ShovelRules? _shovelRules;
    private BreakableTiles? _shovelTiles;
    private Func<LogicalRoomGround, RoomFloorMap?>? _findShovelGround;
    private RoomFloorMap? _shovelGround;
    private readonly ShovelAction _shovel = new();
    public int? ShovelFrame => _shovel.Frame;
    public RoomPuff? ShovelDirt { get; private set; }

    /// <summary>Enable the native shovel action against the actual room metatiles.</summary>
    public void EnableShovel(ShovelRules rules, BreakableTiles tiles, Func<LogicalRoomGround, RoomFloorMap?> lookup)
    {
        (_shovelRules, _shovelTiles, _findShovelGround) = (rules, tiles, lookup);
        EnterShovelGround();
    }

    private void EnterShovelGround()
    {
        _shovel.Reset();
        ShovelDirt = null;
        _shovelGround = !Room.SideView ? _findShovelGround?.Invoke(Room) : null;
    }

    private void TickShovel(ItemButtons pressed, byte direction)
    {
        if (_shovelGround is not { } floor || _shovelRules is not { } rules || _shovelTiles is not { } breakable)
            return;

        if (ShovelDirt is { } dirt)
            ShovelDirt = dirt.Frame == 14 ? null : dirt with { Frame = dirt.Frame + 1 };
        var interrupted = ControlsLocked || Vitality.Health == 0 || Vitality.Knockback != 0;
        var ready = !interrupted && !Sword.LocksMovement && !BombOwnsAction && !_rangedStance.OwnsMovement && _bracelet?.OwnsAction != true &&
            (Restrictions & LinkRestrictions.Movement) == 0 &&
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) == LinkTerrain.Normal;
        var action = Inventory.IsHeld(InventoryItem.Shovel, pressed);
        var starts = _shovel.Frame is null && action && ready;
        var digs = _shovel.Advance(action, ready, interrupted);
        if (starts)
            Facing = LinkWalkPose.FacingFromAngle(Facing, direction);
        if (!digs)
            return;

        var index = rules.Target(Position, Facing);
        var (x, y) = (index & 15, index >> 4);
        var layout = floor.Layout;
        if (x >= layout.Width || y >= layout.Height)
            return;
        var tile = _tiles.MetatileOr(index, layout.TileAt(x, y));
        // To start, only ordinary dirt puffs. Special dig triggers have their own ROM rules.
        if (breakable.Find(floor.CollisionIndex, tile, source: 6) is not { Replacement: not 0, Effect: 0x0a } rule)
            return;
        _tiles.Replace(index, rule.Replacement, floor.Metatiles.CollisionFor(rule.Replacement));
        _gashaGrowth.Mature(1 + rule.GashaMaturity);
        ShovelDirt = new((byte)(y * 16 + 8), (byte)(x * 16 + 8), 0);
        if (_loot.Enabled && _loot.HasRules && rule.DropTable != 0)
            _loot.RollTerrain(rule.DropTable, RoomTileState.CellCenter(index), _tiles, Room.Terrain);
    }
}
