namespace Oracle.Core;

public enum MakuWarpPhase : byte { Walking, Leaving, Entering, Scrolling }

/// <summary>Ordinary ground walking and the rescued Ages Maku route's verified warps.</summary>
public sealed class MakuWalk(GroundWalking walking, RoomCollision tree, RoomCollision lynna,
    RoomTerrain? townTerrain = null, IReadOnlyDictionary<byte, RoomCollision>? road = null)
{
    public const byte TreeRoom = 0x38;
    public const byte TownRoom = 0x48;
    public const byte PathRoom = 0x04;
    public const byte NorthPathRoom = 0x03;

    public const byte PathTopRoom = 0x01;

    public static bool IsPathRoom(byte room) => room is >= PathTopRoom and <= PathRoom;

    private const byte TownDoor = 0x21;
    private const int ExitFrames = 16;
    private const int EntryFrames = 28;
    private readonly record struct Warp(byte Destination, byte Angle, WalkingPosition Entrance,
        bool Instant = false, bool WalkIn = true);
    private Warp _warp;
    private int _warpTick;
    private bool _enteredTownDoor;
    private WalkingPosition _scrollStart;
    private ScreenEdge _scrollDirection;
    private byte _scrollDestination;
    private byte _vramOriginY;
    private int _scrollTick;

    public byte Room { get; private set; } = TreeRoom;
    public WalkingPosition Position { get; private set; } = new(0x5000, 0x6800);
    public RoomCamera Camera { get; private set; }
    public byte Facing { get; private set; } = 2;
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public bool OnStairs { get; private set; }
    public MakuWarpPhase Phase { get; private set; }
    public int CompletedWarps { get; private set; }
    public int CompletedScrolls { get; private set; }
    public int DungeonEntries { get; private set; }
    public WalkingPosition? DungeonCheckpoint { get; private set; }
    public byte? ScrollingTo => Phase == MakuWarpPhase.Scrolling ? _scrollDestination : null;
    public WalkingPosition? Respawn { get; private set; }

    /// <summary>Advance one gameplay frame, with automatic input during native warp movement.</summary>
    public void Tick(DPad input)
    {
        if (Phase == MakuWarpPhase.Scrolling)
        {
            AdvanceScroll();
            return;
        }
        if (Phase != MakuWarpPhase.Walking)
        {
            AdvanceWarp();
            return;
        }

        Angle = walking.AngleFor(input);
        Facing = (byte)LinkWalkPose.FacingFromAngle(Facing, Angle);
        if (IsPathRoom(Room))
        {
            var roomCollision = road![Room];
            var step = MakuPathWalk.Move(walking, roomCollision.Tiles, Position, Angle, out var walls);
            AdjacentWalls = walls;
            Position = step.Position;
            Camera = FollowPathCamera();
            if (step.Request is ScreenEdge.Up or ScreenEdge.Down)
            {
                var northbound = step.Request == ScreenEdge.Up;
                var neighbor = (byte)(Room + (northbound ? -1 : 1));
                if (IsPathRoom(neighbor) && road.TryGetValue(neighbor, out var destination))
                    BeginScroll(neighbor, step.Request.Value, destination);
                else if (!northbound && Room == PathRoom && Position.X < 0x8000)
                    BeginWarp(new(TownRoom, 16, new(0x1800, 0x2800), WalkIn: false));
            }
            return;
        }

        var terrain = Room == TownRoom ? townTerrain : null;
        var collision = (Room == TreeRoom ? tree : lynna).Tiles;
        AdjacentWalls = walking.ScanWalls(Position, collision);
        var surface = terrain?.At(RoomTerrain.TileUnder(Position)) ?? LinkTerrain.Normal;
        OnStairs = surface == LinkTerrain.Stairs;
        var moved = walking.StepOnTerrain(Position, Angle, AdjacentWalls, surface);
        var edge = RoomBoundary.Check(Game.Ages, Room, large: false, outdoors: true, moved.Position, Angle, delay: 0);
        var walkable = GroundWalking.IsOrdinaryGround(edge.Position, collision) ||
            terrain?.At(RoomTerrain.TileAt(edge.Position)) == LinkTerrain.Stairs;
        if (walkable)
            Position = edge.Position;

        // A position warp can trigger even when no direction is held.
        if (Room == TownRoom && road?.ContainsKey(PathRoom) == true)
        {
            if (RoomTerrain.TileAt(Position, yOffset: 4) != TownDoor)
                _enteredTownDoor = false;
            if (TownDoorAccepts(Position, _enteredTownDoor))
            {
                BeginWarp(new(PathRoom, 0, new(0x7800, 0xb000), Instant: true));
                return;
            }
        }

        if (walkable)
        {
            if ((Room, edge.Request) == (TreeRoom, ScreenEdge.Down))
                BeginWarp(new(TownRoom, 16, new(0x5000, 0xf000)));
            else if ((Room, edge.Request) == (TownRoom, ScreenEdge.Up))
                BeginWarp(new(TreeRoom, 0, new(0x5000, 0x8000)));
        }
    }

    /// <summary>Native single-tile warp probe for Lynna City's partially solid left doorway.</summary>
    public static bool TownDoorAccepts(WalkingPosition position, bool justEntered)
    {
        var y = position.Y >> 8;
        return !justEntered && RoomTerrain.TileAt(position, yOffset: 4) == TownDoor
            && ((y + 2) & 15) is >= 4 and <= 13;
    }

    private RoomCamera FollowPathCamera() => Camera.Follow(Position, MakuPathWalk.Width, MakuPathWalk.Height);

    private void BeginScroll(byte destination, ScreenEdge direction, RoomCollision collision)
    {
        var landing = DungeonScroll.AtTick(Position, DungeonScroll.Duration, direction);
        if (!GroundWalking.IsOrdinaryGround(landing.Position, collision.Tiles))
            return;

        _scrollStart = Position;
        _scrollDirection = direction;
        _scrollDestination = destination;
        _scrollTick = 0;
        Phase = MakuWarpPhase.Scrolling;
    }

    private void AdvanceScroll()
    {
        var frame = DungeonScroll.AtTick(_scrollStart, ++_scrollTick, _scrollDirection, _vramOriginY);
        Position = frame.Position;
        Camera = frame.Camera;
        if (!frame.IsComplete)
            return;

        _vramOriginY = frame.VramOriginY;
        Room = _scrollDestination;
        Respawn = Position;
        Phase = MakuWarpPhase.Walking;
        CompletedScrolls++;
    }

    private void BeginWarp(Warp warp)
    {
        _warp = warp;
        _warpTick = -1;
        Phase = MakuWarpPhase.Leaving;
        OnStairs = false;
    }

    private void AdvanceWarp()
    {
        Angle = _warp.Angle;
        Facing = (byte)(Angle >> 3);
        if (Phase == MakuWarpPhase.Leaving)
        {
            _warpTick++;
            if (_warp.Instant || _warpTick >= ExitFrames)
            {
                Phase = MakuWarpPhase.Entering;
                _warpTick = -1;
            }
            else if (_warpTick > 0)
                WalkOnePixel();
            return;
        }

        if (_warpTick < 0)
        {
            Room = _warp.Destination;
            _vramOriginY = 0;
            Position = _warp.Entrance;
            Camera = Room == PathRoom ? RoomCamera.CenterAt(Position, MakuPathWalk.Width, MakuPathWalk.Height) : default;
            AdjacentWalls = 0;
            _warpTick = 0;
            if (!_warp.WalkIn)
            {
                _enteredTownDoor = true;
                CompleteWarp();
            }
            return;
        }
        if (++_warpTick < EntryFrames)
        {
            WalkOnePixel();
            return;
        }

        CompleteWarp();
    }

    private void CompleteWarp()
    {
        Phase = MakuWarpPhase.Walking;
        Respawn = Position;
        CompletedWarps++;
        if (Room == PathRoom)
        {
            DungeonEntries++;
            DungeonCheckpoint = Position;
        }
    }

    private void WalkOnePixel()
        => Position = Position with { Y = unchecked((ushort)(Position.Y + (Angle == 16 ? 0x100 : -0x100))) };
}
