namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly SurfaceSwim _surfaceSwim = new();
    private const byte ZoraRing = 0x3c;
    private FlipperMotion? _flippers;
    private const byte SwimmersRing = 0x15;
    private ItemButtons _swimItemsWasHeld;
    private const int SplashUpdates = 13;
    private readonly List<(WalkingPosition Origin, int Frame)> _swimSplashes = [];
    public bool HasFlippers { get; private set; }
    public FlipperStage Swimming => _surfaceSwim.Stage;
    public int SwimmingVisualFrame { get; private set; }
    public int FlipperSpeed => _surfaceSwim.Speed;
    public int FlipperStrokePhase => _surfaceSwim.StrokePhase;
    public bool BeganFlipperStroke => _surfaceSwim.BeganStroke && Swimming == FlipperStage.Swimming;
    public bool Submerged => _surfaceSwim.Submerged;
    public int DiveVisualFrame => _surfaceSwim.DiveAge;
    public int SurfacingVisualFrame => _surfaceSwim.SurfacingAge;
    public IReadOnlyList<(WalkingPosition Origin, int Frame)> SwimSplashes => _swimSplashes;

    private void AdvanceSwimSplashes()
    {
        for (var index = _swimSplashes.Count - 1; index >= 0; index--)
        {
            var (origin, frame) = _swimSplashes[index];
            if (frame + 1 == SplashUpdates)
                _swimSplashes.RemoveAt(index);
            else
                _swimSplashes[index] = (origin, frame + 1);
        }
    }

    /// <summary>Enable native surface swimming movement for ordinary water.</summary>
    public void EnableFlipperMotion(FlipperMotion motion) => _flippers = motion;

    /// <summary>Grant the passive flippers without changing either equipment slot.</summary>
    public void GrantFlippers() => HasFlippers = true;

    private RoomGroundMotion.Step? MoveWithFlippers(WalkingPosition before, DPad buttons, byte angle, ItemButtons swimPressed)
    {
        if (!HasFlippers || _flippers is not { } data || Room.SideView)
            return null;
        var active = Room.Terrain.At(RoomTerrain.TileUnder(before)) == LinkTerrain.Water;
        var old = Swimming;
        if (_surfaceSwim.Tick(active, angle, (swimPressed & ItemButtons.B) != 0, RingBox.Active == ZoraRing,
                data.SupportsStrokes && (swimPressed & ItemButtons.A) != 0,
                data.SupportsStrokes && RingBox.Active == SwimmersRing, (byte)Facing) is not { } swim)
        {
            SwimmingVisualFrame = 0;
            Vitality.SuppressContact(false);
            return null;
        }
        if (DiveVisualFrame == 0)
            _swimSplashes.Add((before, 0));
        Vitality.SuppressContact(Submerged);
        SwimmingVisualFrame = old == FlipperStage.Dry ? 0 : SwimmingVisualFrame + 1;
        var walls = walking.ScanWalls(before, _tiles.Collisions);
        var moved = swim.Speed == 0 ? before
            : walking.StepAtVelocity(before, swim.Angle, walls, data.Velocity(swim.Speed)).Position;
        var edge = RoomBoundary.Check(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors, moved, swim.Angle, delay: 0);
        return new(RoomGroundMotion.AdvanceBlocks(_floorBlocks, before, edge.Position, buttons, swim.Angle, Facing, walls), walls, edge.Request);
    }
}
