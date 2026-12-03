namespace Oracle.Core;

public enum BraceletStage : byte
{
    Free = 0,
    Grabbing = 0x41,
    Lifting = 0xc2,
    Carrying = 0x83,
}

/// <summary>Dry-ground Power Bracelet fixture for the central stone in Ages $0403.</summary>
public sealed class MakuBraceletLift
{
    public const int StoneIndex = 0x37;
    public const int StoneX = (StoneIndex & 15) * 16;
    public const int StoneY = (StoneIndex >> 4) * 16;
    private const byte StoneTile = 0x15;
    private const byte ClearedTile = 0x4c;
    private const int PullDuration = 11;
    private const int LiftDuration = 13;
    private static readonly WalkingPosition Arrival = new(0x7800, 0x4200);

    private readonly GroundWalking _walking;
    private readonly MutableRoomCollision _collision;
    private bool _aHeld;
    private bool _activate;
    private int _pullTicks;
    private int _liftTicks;

    public WalkingPosition Position { get; private set; } = Arrival;
    public RoomCamera Camera { get; private set; } = RoomCamera.CenterAt(Arrival, MakuPathWalk.Width, MakuPathWalk.Height);
    public BraceletStage Stage { get; private set; }
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public int Facing { get; private set; }

    public bool StoneRemoved => StoneCollision == 0;
    public byte CurrentTile => StoneRemoved ? ClearedTile : StoneTile;
    public byte StoneCollision => _collision.Tiles[StoneIndex];
    public int LiftPose => Stage switch
    {
        BraceletStage.Grabbing => _pullTicks == 0 ? 0 : _pullTicks + 2,
        BraceletStage.Lifting => 13 + _liftTicks,
        _ => throw new InvalidOperationException("No lifting pose outside the lift sequence."),
    };

    // The source object's signed Z position before it reaches carry height.
    public sbyte StoneHeight => Stage switch
    {
        BraceletStage.Lifting => _liftTicks < 7 ? (sbyte)-8 : _liftTicks < 11 ? (sbyte)-6 : (sbyte)-13,
        BraceletStage.Carrying => -13,
        _ => 0,
    };

    public MakuBraceletLift(GroundWalking walking, RoomCollision room)
    {
        if (room.Tiles[StoneIndex] != 15)
            throw new ArgumentException("The Power Bracelet fixture requires the native central stone.", nameof(room));
        _walking = walking;
        _collision = new MutableRoomCollision(room);
    }

    /// <summary>Advance the button edge, native pull and hoist clocks, then ground movement.</summary>
    public void Tick(DPad buttons, bool aHeld)
    {
        var activate = _activate;
        _activate = aHeld && !_aHeld && Stage == BraceletStage.Free;
        _aHeld = aHeld;

        Angle = _walking.AngleFor(buttons);
        AdjacentWalls = _walking.ScanWalls(Position, _collision.Tiles);
        switch (Stage)
        {
            case BraceletStage.Free:
                Walk();
                if (activate && aHeld && CanGrabStone())
                    Stage = BraceletStage.Grabbing;
                break;
            case BraceletStage.Grabbing:
                if (!aHeld || !CanGrabStone())
                {
                    _pullTicks = 0;
                    Stage = BraceletStage.Free;
                    Walk();
                }
                else if ((buttons & DPad.Down) == 0)
                    _pullTicks = 0;
                else if (++_pullTicks == PullDuration)
                {
                    _collision.Replace(StoneIndex, 0);
                    _liftTicks = 0;
                    Stage = BraceletStage.Lifting;
                }
                break;
            case BraceletStage.Lifting:
                if (++_liftTicks == LiftDuration)
                {
                    Stage = BraceletStage.Carrying;
                    Walk();
                }
                break;
            case BraceletStage.Carrying:
                // Throwing is a separate native item mode outside this fixture.
                Walk();
                break;
        }

        Camera = Camera.Follow(Position, MakuPathWalk.Width, MakuPathWalk.Height);
    }

    private bool CanGrabStone()
    {
        if (StoneRemoved || Facing != 0 || (AdjacentWalls & 0xc0) != 0xc0)
            return false;
        var y = (Position.Y >> 8) - 5;
        return ((y & 0xf0) | (Position.X >> 12)) == StoneIndex;
    }

    private void Walk()
    {
        var moved = _walking.StepWithMask(Position, Angle, AdjacentWalls);
        var edge = RoomBoundary.Check(Game.Ages, MakuWalk.NorthPathRoom, large: true, outdoors: false,
            moved.Position, Angle, delay: 0);
        if (GroundWalking.IsOrdinaryGround(edge.Position, _collision.Tiles))
            Position = edge.Position;
        Facing = LinkWalkPose.FacingFromAngle(Facing, Angle);
    }
}
