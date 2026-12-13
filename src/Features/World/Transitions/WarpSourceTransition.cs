namespace Oracles;

/// <summary>Warp departure behavior runs before the destination transition.</summary>
public static class WarpSourceTransition
{
    // constants/common/transitions.s: TRANSITION_SRC_FADEOUT
    public const int FadeOut = 0x02;
    // constants/common/transitions.s: TRANSITION_SRC_LEAVESCREEN
    public const int LeaveScreen = 0x03;
    // constants/common/transitions.s: TRANSITION_SRC_INSTANT
    public const int Instant = 0x04;
}
