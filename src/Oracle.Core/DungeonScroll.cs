namespace Oracle.Core;

/// <summary>A vertical large-room transition in the first Ages dungeon.</summary>
public readonly record struct DungeonScrollFrame(WalkingPosition Position, RoomCamera Camera, byte State, byte ScrollMode,
    byte VramOriginY)
{
    public bool IsComplete => State == 2;
    public byte Scy => unchecked((byte)(Camera.Y + VramOriginY - 16));
}

public static class DungeonScroll
{
    private const int SetupTicks = 4;
    private const int ScrollSpeed = 4;
    private const int MoveTicks = RoomBackground.Height / ScrollSpeed;
    public const int Duration = SetupTicks + MoveTicks + 8;

    /// <summary>Sample the source-relative camera and Link position, then settle in destination coordinates.</summary>
    public static DungeonScrollFrame AtTick(WalkingPosition start, int tick, ScreenEdge direction, byte vramOriginY = 0)
    {
        if ((uint)tick > Duration)
            throw new ArgumentOutOfRangeException(nameof(tick));
        var sign = direction switch
        {
            ScreenEdge.Up => -1,
            ScreenEdge.Down => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
        var motion = Math.Clamp(tick - SetupTicks, 0, MoveTicks);
        var finished = tick == Duration;
        var dy = sign * (motion * 0x80 - (finished ? MakuPathWalk.Height << 8 : 0));
        var position = start with { Y = unchecked((ushort)(start.Y + dy)) };

        var camera = RoomCamera.CenterAt(finished ? position : start, MakuPathWalk.Width, MakuPathWalk.Height);
        if (!finished)
            camera = camera with { Y = camera.Y + sign * motion * ScrollSpeed };

        // The circular VRAM map is not rebased with world coordinates. In
        // the next room its origin is a full room apart, modulo 256 pixels.
        var nextVramOriginY = finished ? unchecked((byte)(vramOriginY + sign * MakuPathWalk.Height)) : vramOriginY;
        return new DungeonScrollFrame(position, camera, tick == 0 ? (byte)3 : finished ? (byte)2 : (byte)5,
            finished ? (byte)1 : (byte)8, nextVramOriginY);
    }
}
