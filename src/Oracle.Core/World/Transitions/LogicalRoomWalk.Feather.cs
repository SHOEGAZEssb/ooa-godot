namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private FeatherMotion? _featherMotion;
    private FeatherJump? _featherJump;

    public short FeatherElevation => _featherJump?.Z ?? 0;
    public int? FeatherFrame => _featherJump is { } jump ? jump.Frame - 1 : null;

    /// <summary>Enable the shared Level 1 top-down Roc's Feather movement.</summary>
    public void EnableFeatherMotion(FeatherMotion motion) => _featherMotion = motion;

    private bool TickFeather(ItemButtons pressed, byte direction)
    {
        if (_featherMotion is not { } motion || Room.SideView)
            return false;

        if (_featherJump is null && Inventory.IsHeld(InventoryItem.Feather, pressed) &&
            Inventory.Level(InventoryItem.Feather) == 1 && !ControlsLocked && !Sword.LocksMovement &&
            Vitality.Health > 0 && Vitality.Knockback == 0 && !BombOwnsAction && ShovelFrame is null &&
            !_rangedStance.OwnsMovement && _bracelet?.OwnsAction != true &&
            (Restrictions & LinkRestrictions.Movement) == 0 &&
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) is LinkTerrain.Normal or LinkTerrain.Stairs)
        {
            _featherJump = new(motion, direction, PegasusTime > 0 && _pegasus is { } boost ? boost.RunningSpeedSteps : 8);
            Audio.Sound(GameplaySound.Jump);
        }

        if (_featherJump is not { } jump)
            return false;
        if (!jump.Advance(direction))
        {
            _featherJump = null;
            Audio.Sound(GameplaySound.Land);
            return false;
        }

        AdjacentWalls = walking.ScanWalls(Position, _tiles.Collisions);
        var moved = jump.Speed == 0 ? Position
            : walking.StepAtVelocity(Position, jump.Angle, AdjacentWalls, motion.Velocity(jump.Speed)).Position;
        Position = RoomBoundary.Check(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors, moved, jump.Angle, delay: 0).Position;
        Facing = LinkWalkPose.FacingFromAngle(Facing, jump.Angle);
        PoseAngle = jump.Angle;
        return true;
    }
}
