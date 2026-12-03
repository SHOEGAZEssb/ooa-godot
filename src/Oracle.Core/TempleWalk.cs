namespace Oracle.Core;

/// <summary>Ordinary movement and verified neighboring screens of spring Temple Remains.</summary>
public sealed class TempleWalk(GroundWalking walking, RoomCollision west, RoomCollision east,
    RoomTerrain? westTerrain = null, RoomTerrain? eastTerrain = null,
    RoomCollision? south = null, RoomTerrain? southTerrain = null,
    byte initialRoom = 0x14, WalkingPosition? initialPosition = null)
{
    public const byte WestRoom = 0x14;
    public const byte EastRoom = 0x15;
    public const byte SouthRoom = 0x24;
    private static readonly WalkingPosition Start = new(0x9680, 0x3880);
    private TempleScrollFrame _frame;
    private ScreenEdge? _scroll;
    private WalkingPosition _scrollStart;
    private int _scrollTick;
    private byte _destination;
    private int _entranceFacing = 1;
    private byte _queuedClash;
    private byte _queuedClashAngle;

    /// <summary>The room whose local coordinates are current until the scroll completes.</summary>
    public byte Room { get; private set; } = initialRoom;
    public WalkingPosition Position { get; private set; } = initialPosition ?? Start;
    public ScreenEdge? Scrolling => _scroll;
    public TemplePit Pit { get; } = new(initialPosition ?? Start);
    public LinkVitality Vitality { get; } = new();
    public LinkSwordSwing Sword { get; } = new();
    public int Facing { get; private set; } = 1;
    public byte PoseAngle { get; private set; } = 0xff;
    public bool ControlsLocked { get; private set; }
    public bool OnStairs { get; private set; }
    public byte AdjacentWalls { get; private set; }
    public byte AngleFor(DPad buttons) => walking.AngleFor(buttons);
    public int CompletedCrossings { get; private set; }
    public int CameraX => _scroll is null ? Origin(Room).X : _frame.CameraX;
    public int CameraY => _scroll is null ? Origin(Room).Y : _frame.CameraY;
    public int WorldX => Origin(Room).X + (unchecked((short)Position.X) >> 8);
    public int WorldY => Origin(Room).Y + (unchecked((short)Position.Y) >> 8);

    public static (int X, int Y) Origin(byte room) => room switch
    {
        WestRoom => (0, 0),
        EastRoom => (RoomBackground.Width, 0),
        SouthRoom => (0, RoomBackground.Height),
        _ => throw new ArgumentOutOfRangeException(nameof(room)),
    };

    private (RoomCollision? Collision, RoomTerrain? Terrain) RoomData(byte room) => room switch
    {
        WestRoom => (west, westTerrain),
        EastRoom => (east, eastTerrain),
        SouthRoom => (south, southTerrain),
        _ => (null, null),
    };

    public DarknutContact? ApplyEnemyContact(DarknutPatrol darknut, SwordImpact outgoing = SwordImpact.None)
    {
        if (Scrolling is not null || Pit.Phase != PitPhase.None || !Vitality.CanBeHit ||
            darknut.ContactWith(Position, outgoing) is not { } hit)
            return null;

        return Vitality.QueueHit(hit) ? hit.Source : null;
    }

    public SwordImpact ResolveSword(LinkSwordArtwork artwork, DarknutPatrol darknut)
    {
        if (!Sword.Active || Scrolling is not null || Pit.Phase != PitPhase.None)
            return SwordImpact.None;

        var impact = darknut.ReceiveSword(artwork.BladeAt(Position, Facing, Sword.Phase), Position,
            out var recoilTicks, out var recoilAngle);
        if (recoilTicks != 0)
        {
            _queuedClash = recoilTicks;
            _queuedClashAngle = recoilAngle;
        }

        return impact;
    }

    public void UpdateWeapon()
    {
        if (_queuedClash != 0)
        {
            Vitality.ApplyWeaponRecoil(_queuedClashAngle, _queuedClash);
            _queuedClash = 0;
        }
    }

    /// <summary>Advance one simulation tick. Scroll consumes ticks rather than the held input.</summary>
    public void Tick(DPad buttons, bool swordHeld = false)
    {
        PoseAngle = AngleFor(buttons);
        ControlsLocked = _scroll is not null || Pit.Phase != PitPhase.None;
        OnStairs = false;
        Vitality.BeginTick(applyQueuedDamage: !ControlsLocked);
        var canSwing = !ControlsLocked && (Vitality.Knockback == 0 || Sword.Active) && Vitality.Health > 0;
        if (Sword.Tick(swordHeld, canSwing))
            Facing = LinkWalkPose.FacingFromAngle(Facing, PoseAngle);
        if (_scroll is { } direction)
        {
            _frame = TempleScroll.AtTick(_scrollStart, ++_scrollTick, direction);
            Position = _frame.Position;
            if (_frame.IsComplete)
            {
                Room = _destination;
                _scroll = null;
                CompletedCrossings++;
                _entranceFacing = Facing;
                _queuedClash = 0;
                Pit.RememberEntrance(Position);
            }

            return;
        }

        if (ControlsLocked)
        {
            Position = Pit.AdvanceRecovery(Position, Vitality);
            if (Pit.Phase == PitPhase.Recovering)
                Facing = _entranceFacing;
            return;
        }

        var (roomCollision, terrain) = RoomData(Room);
        var collision = (roomCollision ?? throw new InvalidOperationException("The active room needs collisions.")).Tiles;
        var tile = RoomTerrain.TileUnder(Position);
        var surface = terrain?.At(tile) ?? LinkTerrain.Normal;
        OnStairs = surface == LinkTerrain.Stairs;
        if (surface == LinkTerrain.Pit)
            Position = Pit.Pull(Position, tile);
        else
            Pit.LeavePit();

        AdjacentWalls = walking.ScanWalls(Position, collision);
        if (Vitality.Knockback > 0)
        {
            var pushed = Vitality.ApplyKnockback(walking, Position, AdjacentWalls);
            Position = RoomBoundary.Check(Game.Seasons, Room, large: false, outdoors: true,
                pushed, 0xff, delay: 0, knockback: true).Position;
            if (Vitality.Knockback != 0)
            {
                ControlsLocked = true;
                return;
            }
        }

        var angle = PoseAngle;
        if (!Sword.Active)
            Facing = LinkWalkPose.FacingFromAngle(Facing, angle);
        if (Sword.Active || (angle & 0x80) != 0 || Pit.TicksOverPit >= 16)
            return;

        var moved = walking.StepOnTerrain(Position, angle, AdjacentWalls, surface);
        var edge = RoomBoundary.Check(Game.Seasons, Room, large: false, outdoors: true, moved.Position, angle, delay: 0);
        // The feet switch speed before the center clears the stair tile.
        if (!GroundWalking.IsOrdinaryGround(edge.Position, collision) &&
            terrain?.At(RoomTerrain.TileUnder(edge.Position)) != LinkTerrain.Pit &&
            terrain?.At(RoomTerrain.TileAt(edge.Position)) != LinkTerrain.Stairs)
            return;

        Position = edge.Position;
        if (edge.Request is not { } request)
            return;

        var destinationRoom = (Room, request) switch
        {
            (WestRoom, ScreenEdge.Right) => EastRoom,
            (EastRoom, ScreenEdge.Left) => WestRoom,
            (WestRoom, ScreenEdge.Down) => SouthRoom,
            (SouthRoom, ScreenEdge.Up) => WestRoom,
            _ => (byte)0,
        };
        if (RoomData(destinationRoom).Collision is not { } destinationData)
            return;

        var destination = destinationData.Tiles;
        var landing = TempleScroll.AtTick(Position, TempleScroll.DurationFor(request), request).Position;
        if (!GroundWalking.IsOrdinaryGround(landing, destination))
            return;

        var x = landing.X >> 8;
        var y = landing.Y >> 8;
        if (walking.BlocksProbe(destination[(y & 0xf0) | (x >> 4)], x, y))
            return;

        _destination = destinationRoom;
        _scroll = request;
        _scrollTick = 0;
        _scrollStart = Position;
        _frame = TempleScroll.AtTick(_scrollStart, 0, request);
    }
}
