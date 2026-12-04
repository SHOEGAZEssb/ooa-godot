namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly SurfaceSwim _surfaceSwim = new();
    private FlipperMotion? _flippers;
    public bool HasFlippers { get; private set; }
    public FlipperStage Swimming => _surfaceSwim.Stage;
    public int SwimmingVisualFrame { get; private set; }

    /// <summary>Enable native surface swimming movement for ordinary water.</summary>
    public void EnableFlipperMotion(FlipperMotion motion) => _flippers = motion;

    /// <summary>Grant the passive flippers without changing either equipment slot.</summary>
    public void GrantFlippers() => HasFlippers = true;

    private RoomGroundMotion.Step? MoveWithFlippers(WalkingPosition before, DPad buttons, byte angle)
    {
        if (!HasFlippers || _flippers is not { } data || Room.SideView)
            return null;
        var active = Room.Terrain.At(RoomTerrain.TileUnder(before)) == LinkTerrain.Water;
        var old = Swimming;
        if (_surfaceSwim.Tick(active, angle) is not { } swim)
        {
            SwimmingVisualFrame = 0;
            return null;
        }
        SwimmingVisualFrame = old == FlipperStage.Dry ? 0 : SwimmingVisualFrame + 1;
        var walls = walking.ScanWalls(before, _tiles.Collisions);
        var moved = swim.Speed == 0 ? before
            : walking.StepAtVelocity(before, swim.Angle, walls, data.Velocity(swim.Speed)).Position;
        var edge = RoomBoundary.Check(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors, moved, swim.Angle, delay: 0);
        return new(RoomGroundMotion.AdvanceBlocks(_floorBlocks, before, edge.Position, buttons, swim.Angle, Facing, walls), walls, edge.Request);
    }
}
