namespace Oracle.Core;

/// <summary>Talk admission and the transient hint for the rescued Maku Tree's ordinary advice.</summary>
public sealed class MakuAdvice(NativeTextbox box)
{
    private const byte AdviceIndex = 3;

    public NativeTextbox Box { get; } = box;
    public byte? MapAdvice { get; private set; }

    public static MakuAdvice Read(Stream source) => new(NativeTextbox.Read(source, AdviceIndex));

    /// <summary>Test the original interaction point ten pixels ahead of grounded Link.</summary>
    public bool TryOpen(byte room, MakuWarpPhase phase, WalkingPosition position, byte facing, bool aPressed)
    {
        if (Box.IsOpen || room != MakuWalk.TreeRoom || phase != MakuWarpPhase.Walking || !aPressed)
            return false;

        var (dx, dy) = facing switch
        {
            0 => (0, -10),
            1 => (10, 0),
            2 => (0, 10),
            3 => (-10, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(facing)),
        };
        var x = ((position.X >> 8) + dx) & 255;
        var y = ((position.Y >> 8) + dy) & 255;
        if (Math.Abs(x - 0x50) >= 8 || Math.Abs(y - 0x40) >= 8)
            return false;

        MapAdvice = AdviceIndex;
        Box.Open();
        return true;
    }

}
