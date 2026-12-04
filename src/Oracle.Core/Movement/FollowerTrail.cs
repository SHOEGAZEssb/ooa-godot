namespace Oracle.Core;

/// <summary>A remembered integer-pixel position and direction, as used by the original follower queue.</summary>
public readonly record struct FollowerPose(byte X, byte Y, byte Facing)
{
    internal static FollowerPose At(WalkingPosition position, int facing)
        => new((byte)(position.X >> 8), (byte)(position.Y >> 8), checked((byte)facing));
}

/// <summary>One shared 16-change trail for a companion following the player.</summary>
public sealed class FollowerTrail
{
    private readonly FollowerPose[] _trail = new FollowerPose[16];
    private int _index;
    public FollowerPose Pose { get; private set; }

    public FollowerTrail(FollowerPose start)
    {
        Array.Fill(_trail, start);
        Pose = start;
    }

    /// <summary>Stationary time does not consume trail entries; turning in place does.</summary>
    public void Observe(FollowerPose leader)
    {
        if (leader == _trail[_index])
            return;
        _index = (_index + 1) & 15;
        Pose = _trail[_index];
        _trail[_index] = leader;
    }

    /// <summary>Rebuild the queue behind the player after the original screen handoff.</summary>
    public void CrossScreen(FollowerPose landing, ScreenEdge direction)
    {
        var (dx, dy, facing) = direction switch
        {
            ScreenEdge.Up => (0, 1, (byte)0),
            ScreenEdge.Right => (-1, 0, (byte)1),
            ScreenEdge.Down => (0, -1, (byte)2),
            ScreenEdge.Left => (1, 0, (byte)3),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
        var x = (int)landing.X;
        var y = (int)landing.Y;
        for (var i = 15; i >= 0; i--)
            _trail[i] = new(unchecked((byte)(x += dx)), unchecked((byte)(y += dy)), facing);
        Pose = _trail[0] with { Facing = Pose.Facing };
        _index = 15;
    }
}
