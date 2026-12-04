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
    public const int ThrowFrames = BraceletAction.ThrowFrames;

    private readonly byte _roomIndex;
    private readonly LiftableStonePlacement _stone;
    private readonly GroundWalking _walking;
    private readonly RoomTileState _collision;
    private readonly ReadOnlyMemory<byte> _metatiles;
    private readonly LinkWalkPose _walkPose;
    private StoneFlight? _flight;
    private readonly BraceletAction _action = new();

    public WalkingPosition Position { get; private set; }
    public RoomCamera Camera { get; private set; }
    public BraceletStage Stage => _action.Stage;
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public int Facing { get; private set; }
    public int WalkFrame => _walkPose.Frame;
    public bool Pushing => _walkPose.Pushing;
    public int? ThrowFrame => _action.ThrowFrame;
    public StoneFlightFrame? Flight => _flight?.Airborne;
    public (byte X, byte Y)? Debris => _flight?.Debris;
    public int DebrisFrame => _flight?.DebrisAge ?? 0;

    public byte StoneTile => _stone.Tile;
    public bool StoneRemoved => StoneCollision == 0;
    public byte CurrentTile => _collision.MetatileOr(_stone.Tile, _stone.Metatile);
    public byte StoneCollision => _collision.Collisions[_stone.Tile];
    public int LiftPose => _action.LiftPose;
    public sbyte StoneHeight => _action.StoneHeight(Facing, WalkFrame);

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
        Angle = _walking.AngleFor(buttons);
        AdjacentWalls = _walking.ScanWalls(Position, _collision.Collisions);
        var carryHeight = StoneHeight;
        var next = _action.Advance(aHeld, (buttons & DPad.Down) != 0,
            Stage == BraceletStage.Grabbing && CanGrabStone());
        if ((next & BraceletStep.Walk) != 0)
            Walk();
        if ((next & BraceletStep.TryGrab) != 0 && CanGrabStone())
            _action.GrabAfterWalk();
        if (next == BraceletStep.Lift)
            _collision.Replace(_stone.Tile, _stone.Replacement, 0);
        else if (next == BraceletStep.Throw)
        {
            Facing = LinkWalkPose.FacingFromAngle(Facing, Angle);
            _flight = new StoneFlight(Position, carryHeight, Facing, moving: (Angle & 0x80) == 0);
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
