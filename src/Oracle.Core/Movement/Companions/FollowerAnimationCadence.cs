namespace Oracle.Core;

/// <summary>Movement-driven clock and the native horizontal comparison during vertical steps.</summary>
public readonly record struct FollowerAnimationCadence(byte StepsPerMotionUpdate, byte VerticalComparisonX,
    byte TurnUpX, byte TurnRightX, byte TurnDownX, byte TurnLeftX)
{
    internal byte TurnComparison(int facing) => facing switch
    {
        0 => TurnUpX,
        1 => TurnRightX,
        2 => TurnDownX,
        3 => TurnLeftX,
        _ => throw new ArgumentOutOfRangeException(nameof(facing)),
    };
}
