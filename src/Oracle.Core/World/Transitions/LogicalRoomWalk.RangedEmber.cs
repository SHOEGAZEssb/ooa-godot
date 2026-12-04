namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private RangedEmberRules? _rangedRules;
    private Func<LogicalRoomGround, RoomMetatileMap?>? _findRangedTerrain;
    private RoomMetatileMap? _rangedTerrain;
    private RoomCamera _rangedCamera;
    private readonly RangedSeedStance _rangedStance = new();

    public RangedEmber? RangedSeed { get; private set; }
    public bool AimingRangedSeed => _rangedStance.Aiming;
    public InventoryItem RangedSeedLauncher => _rangedRules?.CanAim == true ? InventoryItem.SeedShooter : InventoryItem.Slingshot;

    /// <summary>Bind the native ranged seed rules and room collision data independently of equipment.</summary>
    public void EnableRangedSeeds(RangedEmberRules rules, Func<LogicalRoomGround, RoomMetatileMap?> terrain)
    {
        (_rangedRules, _findRangedTerrain) = (rules, terrain);
        EnterRangedSeedRoom();
    }

    private void EnterRangedSeedRoom()
    {
        RangedSeed = null;
        _rangedStance.Reset();
        _rangedTerrain = Room.SideView ? null : _findRangedTerrain?.Invoke(Room);
        if (_rangedTerrain is { } room)
            _rangedCamera = RoomCamera.CenterAt(Position, room.Layout.Width * 16, room.Layout.Height * 16);
    }

    private int? PrepareRangedSeed(ItemButtons held, byte newButtons, byte direction)
    {
        if (_rangedRules is not { } rules || _rangedTerrain is null)
            return null;

        var equipment = RangedSeedLauncher;
        var canUse = ShovelFrame is null && !BombOwnsAction && Inventory.Level(equipment) == 1 && (!ControlsLocked || CanFireFromMinecart) && !Sword.LocksMovement &&
            Vitality.Knockback == 0 && Vitality.Health > 0 && _bracelet?.OwnsAction != true;
        var launch = _rangedStance.Tick(rules, CanFireFromMinecart ? _riderAimFacing : Facing, direction, (newButtons & 0xf0) != 0,
            Inventory.IsHeld(equipment, held), Inventory.IsHeld(equipment, (ItemButtons)(newButtons & 3)),
            canUse, EmberSeeds > 0 && Ember is null && RangedSeed is null);
        if (_rangedStance.OwnsMovement && !CanFireFromMinecart)
            Facing = LinkWalkPose.FacingFromAngle(Facing, (byte)_rangedStance.AimAngle);
        return launch;
    }

    private void TickRangedSeed(int? launch, WalkingPosition? origin = null)
    {
        if (_rangedTerrain is not { } room || _rangedRules is not { } rules)
            return;
        if (RangedSeed is { } seed)
        {
            var wasBurning = seed.Burning;
            seed.Tick(_tiles, room, _rangedCamera, _roomTorches);
            if (!wasBurning && seed.Burning)
                Audio.Sound(GameplaySound.LightTorch);
            if (!seed.Visible)
                RangedSeed = null;
        }
        else if (launch is int angle && _emberRules is { } ember && _emberMotion is { } motion)
        {
            RangedSeed = new(origin ?? Position, angle, rules, ember, motion);
            RangedSeed.Scan(_roomTorches);
            EmberSeeds--;
        }
        _rangedCamera = _rangedCamera.Follow(Position, room.Layout.Width * 16, room.Layout.Height * 16);
    }
}
