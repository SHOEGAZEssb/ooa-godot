namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private int _bombRecovery;
    private OracleBombRules? _bombRules;
    private BreakableTiles? _bombTiles;
    private Func<LogicalRoomGround, RoomFloorMap?>? _findBombFloor;
    private RoomFloorMap? _bombFloor;
    public OracleBomb? Bomb { get; private set; }
    public int BombStock { get; private set; }

    /// <summary>Set the ordinary virtual inventory bomb count.</summary>
    public void SetBombStock(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        BombStock = count;
    }

    /// <summary>Bind the native item and ordinary terrain rules.</summary>
    public void EnableBombs(OracleBombRules rules, BreakableTiles breakable, Func<LogicalRoomGround, RoomFloorMap?> lookup)
    {
        (_bombRules, _bombTiles, _findBombFloor) = (rules, breakable, lookup);
        EnterBombRoom();
    }

    private void EnterBombRoom()
    {
        Bomb = null;
        _bombRecovery = 0;
        _bombFloor = Room.SideView ? null : _findBombFloor?.Invoke(Room);
    }

    private bool PrepareBomb(ItemButtons pressed, byte direction)
    {
        if (_bombRecovery > 0)
            _bombRecovery--;
        if (_bombFloor is null || _bombRules is not { } rules || ControlsLocked || Sword.LocksMovement || ShovelFrame is not null ||
            _rangedStance.OwnsMovement || _bracelet?.OwnsAction == true ||
            Vitality.Knockback != 0 || Vitality.Health == 0 ||
            (Restrictions & LinkRestrictions.Movement) != 0)
            return false;

        var activated = Inventory.IsHeld(InventoryItem.Bomb, pressed);
        var started = false;
        if (Bomb is null && activated && BombStock > 0 &&
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) == LinkTerrain.Normal)
        {
            Bomb = new(Position, Facing, rules);
            BombStock--;
            Audio.Sound(GameplaySound.PickUp);
            started = true;
        }
        else if (Bomb is { Held: true, Update: >= OracleBomb.HoistUpdates } bomb && pressed != ItemButtons.None && direction == 0xff)
        {
            bomb.Drop(Facing);
            Audio.Sound(GameplaySound.Throw);
            _bombRecovery = BraceletAction.ThrowFrames;
        }
        return started;
    }

    private bool BombOwnsAction => BombOwnsMovement || Bomb?.Held == true;

    private bool BombOwnsMovement => _bombRecovery != 0 || Bomb is { Held: true, Update: < OracleBomb.HoistUpdates };

    private void TickBomb(bool started)
    {
        if (started || Bomb is not { } bomb)
            return;
        if (!bomb.Advance(Position, Facing, BraceletWalkFrame))
        {
            Bomb = null;
            return;
        }
        if (bomb.Bounced)
            Audio.Sound(GameplaySound.ObjectLand);
        if (bomb.Stage == OracleBombStage.Burst)
        {
            if (bomb.Update == OracleBomb.BurstUpdate)
                Audio.Sound(GameplaySound.Explosion);
            if (ActiveMinecart is null)
                bomb.TryHitLink(Position, FeatherElevation, Vitality);
            TryBreakBombTile(bomb);
        }
    }

    private void TryBreakBombTile(OracleBomb bomb)
    {
        if (_bombFloor is not { } floor || _bombRules is not { } rules || _bombTiles is not { } breakable ||
            rules.TerrainCell(bomb.Position, bomb.Z, bomb.Update - OracleBomb.BurstUpdate - 1) is not byte cell)
            return;
        var (x, y) = (cell & 15, cell >> 4);
        if (x >= floor.Layout.Width || y >= floor.Layout.Height)
            return;
        var tile = _tiles.MetatileOr(cell, floor.Layout.TileAt(x, y));
        if (breakable.Find(floor.CollisionIndex, tile, source: 4) is not { Replacement: not 0 } rule ||
            rule.Effect != 0 && !OpenCrackedPassage(floor.CollisionIndex, tile, rule))
            return;
        _tiles.Replace(cell, rule.Replacement, floor.Metatiles.CollisionFor(rule.Replacement));
        _gashaGrowth.Mature(rule.GashaMaturity);
        if (_loot.Enabled && _loot.HasRules && rule.DropTable != 0)
            _loot.RollTerrain(rule.DropTable, RoomTileState.CellCenter(cell), _tiles, Room.Terrain);
    }
}
