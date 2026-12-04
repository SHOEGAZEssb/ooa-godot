namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private BoomerangRules? _boomerangRules;
    private ActorMotion? _boomerangActors;
    private ProjectileTerrainRules? _boomerangTerrain;
    private Func<LogicalRoomGround, RoomMetatileMap?>? _findBoomerangRoom;
    private RoomMetatileMap? _boomerangRoom;

    public BoomerangFlight? Boomerang { get; private set; }

    /// <summary>Bind the native returning projectile and shared item collision rules.</summary>
    public void EnableBoomerang(BoomerangRules rules, ActorMotion actors, ProjectileTerrainRules terrain,
        Func<LogicalRoomGround, RoomMetatileMap?> findRoom)
    {
        (_boomerangRules, _boomerangActors, _boomerangTerrain, _findBoomerangRoom) = (rules, actors, terrain, findRoom);
        EnterBoomerangRoom();
    }

    private void EnterBoomerangRoom()
    {
        Boomerang = null;
        _boomerangRoom = Room.SideView ? null : _findBoomerangRoom?.Invoke(Room);
    }

    private void TickBoomerang(ItemButtons pressed, byte direction)
    {
        if (_boomerangRoom is not { } room || _boomerangTerrain is not { } terrain)
            return;
        if (Boomerang is { } projectile)
        {
            projectile.Tick(Position, _tiles, room, terrain);
            if (projectile.State == 0)
                Boomerang = null;
            return;
        }

        if (_boomerangRules is not { } rules || _boomerangActors is not { } actors ||
            Inventory.Level(InventoryItem.Boomerang) != 1 || !Inventory.IsHeld(InventoryItem.Boomerang, pressed) ||
            ControlsLocked || Swimming != FlipperStage.Dry || Sword.LocksMovement || ShovelFrame is not null ||
            BombOwnsAction || _rangedStance.OwnsMovement || _bracelet?.OwnsAction == true ||
            Vitality.Knockback != 0 || Vitality.Health == 0)
            return;
        Boomerang = new(Position, direction < 32 ? direction : Facing * 8, rules, actors);
    }
}
