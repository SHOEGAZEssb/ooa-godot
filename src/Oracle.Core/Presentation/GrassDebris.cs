namespace Oracle.Core;

/// <summary>The native grass-cut interaction's sprite and time since allocation.</summary>
public readonly record struct GrassDebris(WalkingPosition Position, int Age = 0)
{
    internal const int TerminalAge = 33;

    /// <summary>Allocation draws nothing; the final pose is held through the native terminal update.</summary>
    public int? Pose => Age is > 0 and <= TerminalAge ? Math.Min((Age - 1) / 4, GrassDebrisArtwork.PoseCount - 1) : null;
}
