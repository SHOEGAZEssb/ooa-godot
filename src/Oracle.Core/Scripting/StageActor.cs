namespace Oracle.Core;

/// <summary>One staged actor's source animation and fixed-point motion.</summary>
public sealed class StageActor
{
    public const ushort Player = ushort.MaxValue;
    public const ushort Follower = 0xfffd;
    public const int DefaultSize = 24;
    public const byte UnknownOamOrder = byte.MaxValue;
    private readonly byte _loop;
    private readonly byte[] _timing;
    private readonly StageMovement[] _motion;

    private StageActor(ushort anchor, byte x, byte y, byte size, byte loop, byte[] timing, byte[][] frames,
        StageMovement[] motion)
        => (Anchor, X, Y, Size, _loop, _timing, Frames, _motion) = (anchor, x, y, size, loop, timing, frames, motion);

    public ushort Anchor { get; }
    public byte X { get; }
    public byte Y { get; }
    public int Size { get; }
    public IReadOnlyList<byte[]> Frames { get; }
    internal bool HasMotion => _motion.Length != 0;
    internal bool HasOamOrdering => _motion.Any(sample => sample.Order != UnknownOamOrder);

    internal static StageActor Read(BinaryReader data, byte version)
    {
        var anchor = data.ReadUInt16();
        var x = data.ReadByte();
        var y = data.ReadByte();
        var loop = data.ReadByte();
        var count = data.ReadByte();
        var size = version >= 5 ? data.ReadByte() : (byte)DefaultSize;
        if (x >= 160 || y >= 128 || count == 0 || count > (version >= 5 ? 128 : 64) || loop >= count ||
            size is < 8 or > 64 || (size & 1) != 0)
            throw new InvalidDataException("Invalid stage actor.");
        var timing = data.ReadBytes(count);
        if (timing.Length != count || timing.Contains((byte)0))
            throw new InvalidDataException("Invalid stage actor timing.");
        var frames = new byte[count][];
        for (var i = 0; i < count; i++)
        {
            frames[i] = new byte[size * size * 4];
            data.BaseStream.ReadExactly(frames[i]);
        }
        var motion = new StageMovement[version >= 5 ? data.ReadUInt16() : 0];
        if (motion.Length > 4096)
            throw new InvalidDataException("Too many staged motion segments.");
        for (var i = 0; i < motion.Length; i++)
        {
            var duration = data.ReadUInt16();
            var position = new WalkingPosition(data.ReadUInt16(), data.ReadUInt16());
            var dx = data.ReadInt16();
            var dy = data.ReadInt16();
            var visible = data.ReadByte();
            var pose = data.ReadByte();
            var order = version >= 9 ? data.ReadByte() : UnknownOamOrder;
            if (duration == 0 || visible > 1 || pose != byte.MaxValue && pose >= count ||
                order >= 40 && order != UnknownOamOrder)
                throw new InvalidDataException("Invalid staged motion segment.");
            motion[i] = new(duration, position, dx, dy, visible != 0, pose, order);
        }
        return new(anchor, x, y, size, loop, timing, frames, motion);
    }

    internal RoomActorPose At(int age)
    {
        var frame = PoseAt(age);
        var position = new WalkingPosition((ushort)(X << 8), (ushort)(Y << 8));
        if (_motion.Length == 0)
            return new(this, frame, position, true);
        foreach (var motion in _motion.AsSpan()[..^1])
        {
            if (age < motion.Duration)
                return new(this, motion.Pose == byte.MaxValue ? frame : motion.Pose, motion.At(age), motion.Visible, motion.Order);
            age -= motion.Duration;
        }
        var last = _motion[^1];
        return new(this, last.Pose == byte.MaxValue ? frame : last.Pose, last.At(Math.Min(age, last.Duration - 1)), last.Visible, last.Order);
    }

    private int PoseAt(int age)
    {
        var i = 0;
        while (age >= _timing[i])
        {
            age -= _timing[i++];
            if (i == _timing.Length)
                i = _loop;
        }
        return i;
    }

    private readonly record struct StageMovement(ushort Duration, WalkingPosition Position, short Dx, short Dy, bool Visible, byte Pose, byte Order)
    {
        internal WalkingPosition At(int age) => new(unchecked((ushort)(Position.X + age * Dx)),
            unchecked((ushort)(Position.Y + age * Dy)));
    }
}

public readonly record struct RoomActorPose(StageActor Actor, int Index, WalkingPosition Position, bool Visible, byte OamOrder = StageActor.UnknownOamOrder)
{
    /// <summary>CGB uses lower OAM indices in front. Scene rendering submits these actors last.</summary>
    public static IEnumerable<RoomActorPose> BackToFront(IEnumerable<RoomActorPose> actors)
        => actors.OrderByDescending(pose => pose.OamOrder);
}
