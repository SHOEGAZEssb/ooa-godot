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

    private void SpawnWaterSplash(WalkingPosition origin)
    {
        _swimSplashes.Add((origin, 0));
        Audio.Sound(GameplaySound.Splash);
    }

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

    /// <summary>Replace one test-cell before gameplay, without changing imported assets.</summary>
    public void SeedWaterFixture(byte tile, byte metatile, byte collision)
    {
        if (_frame != 0 || !Room.Large || tile >= _tiles.Collisions.Length)
            throw new InvalidOperationException("The water fixture requires a fresh large-room session.");
        _tiles.ReplaceTerrain(Room.Terrain, tile, metatile, collision, LinkTerrain.Water);
    }

    /// <summary>Enable native surface swimming movement for ordinary water.</summary>
    public void EnableFlipperMotion(FlipperMotion motion) => _flippers = motion;

    /// <summary>Grant the passive flippers without changing either equipment slot.</summary>
    public void GrantFlippers() => HasFlippers = true;

    private bool IsSurfaceSwimWater(WalkingPosition position)
    {
        if (Underwater)
            return false;
        var kind = _tiles.EffectiveTerrain(Room.Terrain)!.At(RoomTerrain.TileUnder(position));
        return kind == LinkTerrain.Water || HasMermaidSuit && kind == LinkTerrain.SeaWater;
    }

    private RoomGroundMotion.Step? MoveWithFlippers(WalkingPosition before, DPad buttons, byte angle,
        ItemButtons swimPressed, bool directionPressed)
    {
        if (_flippers is not { } data || Room.SideView)
            return null;
        var ring = data.SupportsStrokes && RingBox.Active == SwimmersRing;
        if (Underwater && data.SupportsStrokes)
        {
            if (!_mermaidMotion.Active)
                _mermaidMotion.Start(angle: 0); // native room reload clears the object's angle before normal movement
            return MoveInWater(before, buttons, data, _mermaidMotion.Tick(angle, directionPressed, ring));
        }
        if (!HasFlippers)
            return null;

        var active = IsSurfaceSwimWater(before);
        var old = Swimming;
        var mermaid = HasMermaidSuit && data.SupportsStrokes;
        var heldAngle = _surfaceSwim.TravelAngle;
        if (_surfaceSwim.Tick(active, angle, (swimPressed & ItemButtons.B) != 0, RingBox.Active == ZoraRing,
                !mermaid && data.SupportsStrokes && (swimPressed & ItemButtons.A) != 0, ring, (byte)Facing, mermaid) is not { } swim)
        {
            _mermaidMotion.Reset();
            SwimmingVisualFrame = 0;
            Vitality.SuppressContact(false);
            return null;
        }
        if (DiveVisualFrame == 0)
            SpawnWaterSplash(before);
        Vitality.SuppressContact(Submerged);
        SwimmingVisualFrame = old == FlipperStage.Dry ? 0 : SwimmingVisualFrame + 1;
        if (mermaid && Swimming == FlipperStage.Swimming)
        {
            if (!_mermaidMotion.Active)
                _mermaidMotion.Start(heldAngle, ring ? 7 : 4);
            swim = _mermaidMotion.Tick(angle, directionPressed, ring);
        }
        return MoveInWater(before, buttons, data, swim);
    }

    private RoomGroundMotion.Step MoveInWater(WalkingPosition before, DPad buttons, FlipperMotion data, (byte Angle, int Speed) swim)
    {
        var walls = walking.ScanWalls(before, _tiles.Collisions);
        var moved = swim.Speed == 0 ? before
            : walking.StepAtVelocity(before, swim.Angle, walls, data.Velocity(swim.Speed)).Position;
        var edge = RoomBoundary.Check(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors, moved, swim.Angle, delay: 0);
        return new(RoomGroundMotion.AdvanceBlocks(_floorBlocks, before, edge.Position, buttons, swim.Angle, Facing, walls), walls, edge.Request);
    }
}
