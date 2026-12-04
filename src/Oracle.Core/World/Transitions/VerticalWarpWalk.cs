namespace Oracle.Core;

/// <summary>Fixed-speed vertical movement while a standard screen warp owns Link.</summary>
internal static class VerticalWarpWalk
{
    internal const int SourceUpdates = 17;
    internal const int DestinationUpdates = 28;

    private static int Delta(byte angle) => angle == 16 ? 0x100 : -0x100;

    internal static WalkingPosition Step(WalkingPosition position, byte angle)
        => position with { Y = unchecked((ushort)(position.Y + Delta(angle))) };

    internal static WalkingPosition SourcePosition(WalkingPosition start, int update, byte angle)
    {
        var steps = Math.Clamp(update - 1, 0, SourceUpdates - 2);
        return start with { Y = unchecked((ushort)(start.Y + steps * Delta(angle))) };
    }
}

/// <summary>Source-backed vertical edge departure with an optional room flag.</summary>
public readonly record struct VerticalEdgeWarpPlacement(byte SourceGroup, byte SourceRoom, ScreenEdge Edge,
    byte DestinationGroup, byte DestinationRoom, byte StartX, byte StartY, byte RequiredRoomFlag)
{
    internal WalkingPosition LandAt(WalkingPosition source)
        => new((ushort)((StartX << 8) | (source.X & 255)), (ushort)((StartY << 8) | (source.Y & 255)));
}
