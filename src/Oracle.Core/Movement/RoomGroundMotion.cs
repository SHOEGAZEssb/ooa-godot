namespace Oracle.Core;

/// <summary>One ordinary ground update shared by room, story, and puzzle hosts.</summary>
internal readonly struct RoomGroundMotion(GroundWalking walking, byte room, bool large, bool outdoors,
    RoomTileState tiles, RoomTerrain? terrain)
{
    internal readonly record struct Sample(LinkTerrain Surface, byte Walls);
    internal readonly record struct Step(WalkingPosition Position, byte Walls, ScreenEdge? Request);

    internal (WalkingPosition Position, LinkTerrain Surface) ApplyConveyor(WalkingPosition position, byte previousWalls)
    {
        var surface = terrain?.At(RoomTerrain.TileUnder(position)) ?? LinkTerrain.Normal;
        if (surface is not (>= LinkTerrain.ConveyorUp and <= LinkTerrain.ConveyorLeft))
            return (position, LinkTerrain.Normal);
        var angle = (byte)(((byte)surface - (byte)LinkTerrain.ConveyorUp) << 3);
        return (walking.StepAtHalfSpeed(position, angle, previousWalls).Position, surface);
    }

    internal void ApplySpikes(WalkingPosition position, byte previousAngle, bool protectedAtStart, LinkVitality vitality)
    {
        if (!protectedAtStart && terrain?.At(RoomTerrain.TileUnder(position)) == LinkTerrain.Spikes)
            vitality.ApplySpikeHit((byte)(previousAngle ^ 0x10));
    }

    // Probe after the native pit pull, not at the original position.
    internal Sample SampleFloor(ref WalkingPosition position, OrdinaryPit pit)
    {
        var surface = pit.SampleFloor(ref position, terrain);
        return new(surface, walking.ScanWalls(position, tiles.Collisions));
    }

    // The host chooses whether the input is allowed; a moving block still advances.
    internal Step Move(WalkingPosition before, Sample? floor, DPad input, byte angle, int facing, FloorBlockSet? blocks,
        bool canSteer = true, bool allowWater = false, ReadOnlySpan<byte> velocity = default, bool allowLava = false)
    {
        var walls = floor?.Walls ?? 0;
        var moved = !canSteer ? new BoundaryFrame(before, 0, null)
            : floor is { } sample
                ? walking.MoveFromFloor(room, large, outdoors, tiles.Collisions, before, angle, walls,
                    sample.Surface, terrain, allowPits: true, allowWater: allowWater, velocity: velocity, allowLava: allowLava)
                : walking.MoveInRoom(room, large, outdoors, tiles.Collisions, before, angle, out walls, terrain, allowWater, velocity);
        return new(AdvanceBlocks(blocks, before, moved.Position, input, angle, facing, walls), walls, moved.Request);
    }

    internal static WalkingPosition Recover(OrdinaryPit pit, LinkVitality vitality, FloorBlockSet? blocks,
        WalkingPosition position, int entranceFacing, ref int facing)
    {
        var recovered = pit.AdvanceRecovery(position, vitality);
        if (pit.Phase == PitPhase.Recovering)
            facing = entranceFacing;
        return AdvanceBlocks(blocks, recovered, recovered, DPad.None, 0xff, facing, 0);
    }

    internal static WalkingPosition AdvanceBlocks(FloorBlockSet? blocks, WalkingPosition before, WalkingPosition moved,
        DPad input, byte angle, int facing, byte walls)
        => blocks?.Tick(before, moved, input, angle, facing, walls) ?? moved;
}
