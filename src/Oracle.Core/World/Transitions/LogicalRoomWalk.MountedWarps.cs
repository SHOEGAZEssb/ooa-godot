namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, (RoomMetatileMap Map, IEnumerable<RoomObjectRecord> Objects)?>? _admitMountedWarps;
    private MountedWarpCatalog? _mountedWarpCatalog;
    private MountedWarpGate[] _mountedWarpGates = [];
    private (LogicalRoomGround Target, DirectRoomLanding Landing, DirectRoomFade Fade)? _mountedWarp;
    private ScreenEdge? _mountedEdge;

    public bool MountedWarpActive => _mountedWarp is not null;
    public int MountedWarpFade => _mountedWarp?.Fade.WhiteAmount ?? 0;

    /// <summary>Install mounted gates from room objects and the native waterfall destination table.</summary>
    public void EnableMountedWarps(MountedWarpCatalog catalog,
        Func<LogicalRoomGround, (RoomMetatileMap Map, IEnumerable<RoomObjectRecord> Objects)?> admission)
    {
        (_mountedWarpCatalog, _admitMountedWarps) = (catalog, admission);
        EnterMountedWarpRoom();
    }

    /// <summary>Start a diagnostic route already mounted without modifying any gates or terrain.</summary>
    public void StartMountedCompanionFixture()
    {
        if (_companionMotion is null || _admitMountedWarps?.Invoke(Room) is not { } admission || !Room.Outdoors ||
            _mountedWarpGates.Length == 0)
            throw new InvalidOperationException("A mounted approach requires an original outdoor companion warp.");
        var x = Position.X >> 12;
        var y = Position.Y >> 12;
        if (x >= admission.Map.Layout.Width || y >= admission.Map.Layout.Height)
            throw new ArgumentOutOfRangeException(nameof(Position), "The riding start is outside the room.");
        Companion = RideableCompanion.RiddenFixture(Position, Facing);
        (_companionLayout, _companionCollisionProfile) = (admission.Map.Layout, admission.Map.CollisionIndex);
    }

    private void EnterMountedWarpRoom()
    {
        _mountedEdge = null;
        _mountedWarpGates = _admitMountedWarps?.Invoke(Room) is { } admission && _mountedWarpCatalog is not null
            ? _mountedWarpCatalog.Admit(admission.Objects) : [];
    }

    private bool OfferMountedWarp(ScreenEdge? leaving = null)
    {
        foreach (var gate in _mountedWarpGates)
        {
            if (!gate.Admits(Position, Companion is { Phase: CompanionRidePhase.Riding }, leaving) ||
                admit(gate.Rule.Destination) is not { } target ||
                _admitMountedWarps?.Invoke(target) is not { } admission ||
                (gate.Rule.Tile & 15) >= admission.Map.Layout.Width || gate.Rule.Tile >> 4 >= admission.Map.Layout.Height)
                continue;
            _mountedWarp = (target, new(gate.Rule.Tile, (byte)Facing), new(stepsPerShade: 1));
            _mountedEdge = null;
            return true;
        }
        return false;
    }

    private WalkingPosition ClampMountedPosition(WalkingPosition requested, byte direction)
    {
        var boundary = RoomBoundary.Check(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors, requested, direction, delay: 0);
        // Edge-based return objects see the scroll request on the following object update.
        _mountedEdge ??= boundary.Request;
        return boundary.Position;
    }

    private bool TickMountedWarp()
    {
        if (_mountedWarp is not { } warp)
            return false;
        ControlsLocked = true;
        PoseAngle = 0xff;
        var landed = warp.Fade.Landed;
        warp.Fade.Tick();
        if (!landed && warp.Fade.Landed)
        {
            Position = warp.Landing.LandAt(Position);
            Companion!.Relocate(Position);
            AdjacentWalls = 0;
            Enter(warp.Target, null, warpArrivalTile: warp.Landing.Tile, preserveMount: true);
            _enteredWarpTile = warp.Landing.Tile;
            _weaponContact.Clear();
            RememberFloorEntrance();
        }
        if (warp.Fade.Complete)
            _mountedWarp = null;
        return true;
    }
}
