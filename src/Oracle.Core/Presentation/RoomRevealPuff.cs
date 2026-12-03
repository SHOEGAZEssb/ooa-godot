namespace Oracle.Core;

/// <summary>The native puff used by scripts that reveal a room tile.</summary>
public static class RoomRevealPuff
{
    public const int Duration = 19;
    public const int Size = 24;
    public static int? FrameAt(int elapsed) => (uint)elapsed < Duration ? elapsed : null;
}
