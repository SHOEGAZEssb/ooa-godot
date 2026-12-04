namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, (WalkingPosition Position, RoomLayout Layout, byte CollisionProfile)?>? _admitCompanion;
    private ActorMotion? _companionMotion;
    private ObjectWaterHazards? _companionHazards;
    private RoomLayout? _companionLayout;
    private byte _companionCollisionProfile;

    public RideableCompanion? Companion { get; private set; }

    /// <summary>Admit a rideable companion separately from story scripts that make it available.</summary>
    public void EnableCompanion(ActorMotion motion, ObjectWaterHazards hazards,
        Func<LogicalRoomGround, (WalkingPosition Position, RoomLayout Layout, byte CollisionProfile)?> admit)
    {
        (_companionMotion, _companionHazards, _admitCompanion) = (motion, hazards, admit);
        EnterCompanionRoom();
    }

    private void EnterCompanionRoom(bool preserveMount = false)
    {
        if (preserveMount && Companion is { Phase: CompanionRidePhase.Riding } &&
            _admitMountedWarps?.Invoke(Room) is { } admission)
        {
            (_companionLayout, _companionCollisionProfile) = (admission.Map.Layout, admission.Map.CollisionIndex);
            return;
        }
        Companion = null;
        _companionLayout = null;
        if (_admitCompanion?.Invoke(Room) is { } placement)
        {
            Companion = new(placement.Position);
            (_companionLayout, _companionCollisionProfile) = (placement.Layout, placement.CollisionProfile);
        }
    }

    private bool TickCompanion(byte direction, ItemButtons pressed)
    {
        if (Companion is not { } companion || _companionLayout is not { } layout || ControlsLocked)
            return false;
        switch (companion.Phase)
        {
            case CompanionRidePhase.Waiting:
                if (Vitality.Health == 0 || Vitality.Knockback != 0 || _featherJump is not null ||
                    Swimming != FlipperStage.Dry || Underwater || _bracelet?.OwnsAction == true ||
                    Sword.Active || (Restrictions & LinkRestrictions.Movement) != 0 ||
                    Room.Terrain.At(RoomTerrain.TileUnder(Position)) is LinkTerrain.Pit or LinkTerrain.WarpPit ||
                    !companion.TryMount(Position))
                    return false;
                break;
            case CompanionRidePhase.Mounting:
                Position = companion.AdvanceMount(Position);
                break;
            case CompanionRidePhase.Riding:
                if (_mountedEdge is { } edge)
                {
                    _mountedEdge = null;
                    if (OfferMountedWarp(edge))
                        break;
                }
                if (companion.TryDismount(out var rider))
                {
                    Position = rider;
                    break;
                }
                if ((pressed & ItemButtons.B) != 0)
                {
                    companion.RequestDismount();
                    break;
                }
                companion.Ride(direction, walking, _companionMotion!, _tiles.Collisions, TileAt,
                    _companionHazards!, _companionCollisionProfile,
                    requested => ClampMountedPosition(requested, direction));
                Position = companion.Position;
                Facing = companion.Direction;
                OfferMountedWarp();
                break;
            case CompanionRidePhase.Dismounting:
                if (!companion.AdvanceDismount())
                    return false;
                break;
            case CompanionRidePhase.Recovering:
                companion.AllowRemountWhenClear(Position);
                return false;
        }
        if (companion.Phase == CompanionRidePhase.Riding)
            Facing = companion.Direction;
        PoseAngle = 0xff;
        ControlsLocked = true;
        return true;

        byte TileAt(int cell)
        {
            var x = cell & 15;
            var y = cell >> 4;
            return x < layout.Width && y < layout.Height ? _tiles.MetatileOr(cell, layout.TileAt(x, y)) : (byte)0;
        }
    }
}
