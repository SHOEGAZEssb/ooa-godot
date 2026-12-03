namespace Oracle.Core;

public enum BraceletStage : byte
{
    Free = 0,
    Grabbing = 0x41,
    Lifting = 0xc2,
    Carrying = 0x83,
}

/// <summary>A floor object's original tile, collision, and replacement on lift.</summary>
public readonly record struct LiftableStonePlacement(byte Tile, byte Metatile, byte Collision, byte Replacement);

/// <summary>Native Ages Power Bracelet lift, carry and throw for a stone in a large, dry top-down room.</summary>
public sealed class BraceletLift
{
    private const int PullDuration = 11;
    private const int LiftDuration = 13;
    public const int ThrowFrames = 9;

    private readonly byte _roomIndex;
    private readonly LiftableStonePlacement _stone;
    private readonly GroundWalking _walking;
    private readonly RoomTileState _collision;
    private readonly ReadOnlyMemory<byte> _metatiles;
    private readonly LinkWalkPose _walkPose;
    private StoneFlight? _flight;
    private bool _aHeld;
    private bool _activate;
    private int _pullTicks;
    private int _liftTicks;

    public WalkingPosition Position { get; private set; }
    public RoomCamera Camera { get; private set; }
    public BraceletStage Stage { get; private set; }
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public int Facing { get; private set; }
    public int WalkFrame => _walkPose.Frame;
    public bool Pushing => _walkPose.Pushing;
    public int? ThrowFrame { get; private set; }
    public StoneFlightFrame? Flight => _flight?.Airborne;
    public (byte X, byte Y)? Debris => _flight?.Debris;
    public int DebrisFrame => _flight?.DebrisAge ?? 0;

    public byte StoneTile => _stone.Tile;
    public bool StoneRemoved => StoneCollision == 0;
    public byte CurrentTile => _collision.MetatileOr(_stone.Tile, _stone.Metatile);
    public byte StoneCollision => _collision.Collisions[_stone.Tile];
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
        BraceletStage.Carrying => ((Facing & 1) != 0 && (WalkFrame & 1) == 0) ? (sbyte)-14 : (sbyte)-13,
        _ => 0,
    };

    public BraceletLift(GroundWalking walking, RoomCollision room, LinkWalkSprite link,
        ReadOnlyMemory<byte> metatiles, byte roomIndex, WalkingPosition start, LiftableStonePlacement stone)
    {
        if (metatiles.Length != room.Tiles.Length || stone.Tile >= room.Tiles.Length ||
            stone.Collision == 0 || room.Tiles[stone.Tile] != stone.Collision || metatiles.Span[stone.Tile] != stone.Metatile)
            throw new ArgumentException("The liftable object does not match the room's original tile and collision data.", nameof(stone));
        _walking = walking;
        _walkPose = new LinkWalkPose(link, direction: 0);
        _metatiles = metatiles;
        _collision = new RoomTileState(room);
        _roomIndex = roomIndex;
        _stone = stone;
        Position = start;
        Camera = RoomCamera.CenterAt(start, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
    }

    /// <summary>Advance the button edge, native pull and hoist clocks, then ground movement.</summary>
    public void Tick(DPad buttons, bool aHeld)
    {
        var activate = _activate;
        var pressed = aHeld && !_aHeld;
        _activate = pressed && Stage == BraceletStage.Free && ThrowFrame is null;
        _aHeld = aHeld;

        Angle = _walking.AngleFor(buttons);
        AdjacentWalls = _walking.ScanWalls(Position, _collision.Collisions);
        switch (Stage)
        {
            case BraceletStage.Free:
                if (ThrowFrame is { } throwing)
                {
                    if (throwing + 1 < ThrowFrames)
                    {
                        ThrowFrame = throwing + 1;
                        break;
                    }
                    ThrowFrame = null;
                }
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
                    _collision.Replace(_stone.Tile, _stone.Replacement, 0);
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
                if (pressed)
                {
                    var carryZ = StoneHeight;
                    Facing = LinkWalkPose.FacingFromAngle(Facing, Angle);
                    _flight = new StoneFlight(Position, carryZ, Facing, moving: (Angle & 0x80) == 0);
                    Stage = BraceletStage.Free;
                    ThrowFrame = 0;
                }
                else
                    Walk();
                break;
        }

        _walkPose.Tick(Angle, scrolling: false, buttons, AdjacentWalls);
        _walkPose.SetFacing(Facing);
        _flight?.Tick(_collision.Collisions, _metatiles.Span);
        Camera = Camera.Follow(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
    }

    private bool CanGrabStone()
    {
        if (StoneRemoved || Facing != 0 || (AdjacentWalls & 0xc0) != 0xc0)
            return false;
        var y = (Position.Y >> 8) - 5;
        return ((y & 0xf0) | (Position.X >> 12)) == _stone.Tile;
    }

    private void Walk()
    {
        var moved = _walking.StepWithMask(Position, Angle, AdjacentWalls);
        var edge = RoomBoundary.Check(Game.Ages, _roomIndex, large: true, outdoors: false,
            moved.Position, Angle, delay: 0);
        if (GroundWalking.IsOrdinaryGround(edge.Position, _collision.Collisions))
            Position = edge.Position;
        Facing = LinkWalkPose.FacingFromAngle(Facing, Angle);
    }
}
