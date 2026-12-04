namespace Oracle.Core;

/// <summary>Fixed controller inputs for demonstrating an arrow and an enemy drop in the shared room engine.</summary>
public static class PartOverlapReplay
{
    /// <summary>Face south once, then use an ordinary sword tap every seventeen updates.</summary>
    public static (DPad Move, ItemButtons Item) Input(int tick)
        => (tick == 1 ? DPad.Down : DPad.None,
            tick >= 42 && (tick - 42) % 17 == 0 ? ItemButtons.B : ItemButtons.None);
}
