namespace Oracle.Core;

/// <summary>Native block and stair trigger in the past Maku Road room $0409.</summary>
public sealed class MakuPushWalk(GroundWalking walking, RoomCollision room)
{
    public const int SourceTile = 0x2a;
    public const int DestinationTile = 0x2b;
    public const int StairTile = 0x1a;
    private const int PushDelay = 20;
    private const int SlideTicks = 32;
    private const int ReleaseEnemyGateAt = 30;
    private const int MarkRoomSolvedAt = 32;
    private const int FirstPuffAt = 34;
    private const int PublishStairsAt = 49;
    public const int PuffTicks = 19;
    private static readonly WalkingPosition Arrival = new(0x9600, 0x2800);

    private readonly MutableRoomCollision _collision = new(room);
    private int _roomUpdates;
    private int _pushHold;
    private int _sincePush = -1;
    private bool _rightPushPose;
    private int _facing = 1;
    private int _handoffUpdates;

    public WalkingPosition Position { get; private set; } = Arrival;
    public WalkingPosition? BlockPosition => _sincePush is >= 0 and < SlideTicks - 1
        ? new WalkingPosition((ushort)(0xa800 + (_sincePush + 1) * 0x80), 0x2600)
        : null;
    public RoomCamera Camera { get; private set; } = RoomCamera.CenterAt(Arrival, MakuPathWalk.Width, MakuPathWalk.Height);
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public bool SourceFloored => _sincePush >= 0;
    public bool BlockPlaced => _sincePush >= SlideTicks - 1;
    public bool StairsVisible => _sincePush >= PublishStairsAt;
    public int? PuffFrame => _sincePush is >= FirstPuffAt and < FirstPuffAt + PuffTicks ? _sincePush - FirstPuffAt : null;
    public byte RoomFlags => _sincePush >= MarkRoomSolvedAt ? (byte)0x90 : (byte)0x10;
    public byte EnemyGate => _roomUpdates > 0 && _sincePush < ReleaseEnemyGateAt ? (byte)1 : (byte)0;
    public byte SourceMetatile => SourceFloored ? (byte)0xa0 : _roomUpdates == 1 ? (byte)0x1d : (byte)0x19;
    public byte DestinationMetatile => BlockPlaced ? (byte)0x1d : (byte)0xa2;
    public byte StairMetatile => StairsVisible ? (byte)0x45 : (byte)0x43;
    public ReadOnlySpan<byte> Collisions => _collision.Tiles;
    public bool DescentRequested { get; private set; }
    public bool InRewardRoom => _handoffUpdates == 2;
    public ushort Room => InRewardRoom ? (ushort)0x0605 : (ushort)0x0409;
    public int Facing => _facing;

    /// <summary>Advance Link, the original one-way pushblock, then its room script.</summary>
    public void Tick(DPad input)
    {
        if (DescentRequested)
        {
            if (_handoffUpdates < 2 && ++_handoffUpdates == 2)
            {
                Position = new WalkingPosition(0x2800, 0x0800);
                Camera = RoomCamera.CenterAt(Position, MakuPathWalk.Width, MakuPathWalk.Height);
                _facing = 2;
            }
            Angle = 0xff;
            return;
        }
        _roomUpdates++;
        Angle = walking.AngleFor(input);
        var startPush = _sincePush < 0 && _rightPushPose && Angle == 8 && IsAtBlockFace()
            ? ++_pushHold == PushDelay
            : false;
        if (_sincePush < 0 && (!_rightPushPose || Angle != 8 || !IsAtBlockFace()))
            _pushHold = 0;

        var before = Position;
        var step = MakuPathWalk.Move(walking, _collision.Tiles, before, Angle, out var walls);
        AdjacentWalls = walls;
        Position = step.Position;
        _facing = LinkWalkPose.FacingFromAngle(_facing, Angle);
        _rightPushPose = _facing == 1 && (input & DPad.Right) != 0 && (walls & 3) == 3;

        if (startPush)
        {
            _sincePush = 0;
            _collision.Replace(SourceTile, 0);
        }
        else if (_sincePush >= 0 && _sincePush < FirstPuffAt + PuffTicks)
            _sincePush++;

        if (_sincePush is >= 0 and < SlideTicks)
        {
            var block = (0xa800 + (_sincePush + 1) * 0x80) >> 8;
            KeepOutOfMovingBlock(before, block);
            if (BlockPlaced)
                _collision.Replace(DestinationTile, 15);
        }

        if (StairsVisible && OnStairEntrance(Position))
            DescentRequested = true;
        Camera = Camera.Follow(Position, MakuPathWalk.Width, MakuPathWalk.Height);
    }

    private bool IsAtBlockFace()
    {
        var x = Position.X >> 8;
        var y = Position.Y >> 8;
        return ((y & 0xf0) | ((x + 7) >> 4)) == SourceTile &&
            (x & 15) is >= 3 and <= 13 && (y & 15) is >= 3 and <= 13;
    }

    private static bool OnStairEntrance(WalkingPosition position)
    {
        var y = (position.Y >> 8) + 4;
        var x = position.X >> 8;
        return ((y & 0xf0) | (x >> 4)) == StairTile &&
            (y & 15) is >= 4 and <= 13 && (x & 15) is >= 4 and <= 13;
    }

    private void KeepOutOfMovingBlock(WalkingPosition from, int blockX)
    {
        if (Math.Abs((Position.Y >> 8) - 0x26) > 12)
            return;
        var (min, max) = ((blockX - 12) << 8, (blockX + 12) << 8);
        if ((from.X >> 8) < blockX && Position.X > min)
            Position = Position with { X = (ushort)min };
        else if ((from.X >> 8) > blockX && Position.X < max)
            Position = Position with { X = (ushort)max };
    }
}
