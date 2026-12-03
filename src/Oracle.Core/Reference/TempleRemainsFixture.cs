namespace Oracle.Core;

/// <summary>Legacy native-proof scene data and screen coordinates, not a gameplay system.</summary>
public sealed class TempleRemainsFixture
{
    public const byte WestRoom = 0x14;
    public const byte EastRoom = 0x15;
    public const byte SouthRoom = 0x24;
    private readonly LogicalRoomWalk _walk;

    public TempleRemainsFixture(GroundWalking walking, OverworldEdges edges, WarpCatalog warps,
        LogicalRoomGround west, LogicalRoomGround east, LogicalRoomGround? south = null,
        byte initialRoom = WestRoom, WalkingPosition? initialPosition = null)
    {
        var rooms = new Dictionary<LayoutAddress, LogicalRoomGround> { [west.Address] = west, [east.Address] = east };
        if (south is not null)
            rooms.Add(south.Address, south);
        _walk = new LogicalRoomWalk(walking, edges, warps, rooms.GetValueOrDefault, rooms[new(0, initialRoom)],
            initialPosition ?? new WalkingPosition(0x9680, 0x3880));
        _walk.EnableGroundEffects(initialFacing: 1);
    }

    public byte Room => _walk.Room.Address.Index;
    public WalkingPosition Position => _walk.Position;
    public ScreenEdge? Scrolling => _walk.Scrolling;
    public OrdinaryPit Pit => _walk.Pit!;
    public LinkVitality Vitality => _walk.Vitality;
    public LinkSwordSwing Sword => _walk.Sword;
    public int Facing => _walk.Facing;
    public byte PoseAngle => _walk.PoseAngle;
    public bool ControlsLocked => _walk.ControlsLocked;
    public bool OnStairs => _walk.OnStairs;
    public byte AdjacentWalls => _walk.AdjacentWalls;
    public int CompletedCrossings => _walk.CompletedCrossings;
    public int CameraX => Scrolling is null ? Origin(Room).X : _walk.ScrollFrame.CameraX;
    public int CameraY => Scrolling is null ? Origin(Room).Y : _walk.ScrollFrame.CameraY;
    public int WorldX => Origin(Room).X + SmallRoomScroll.PixelPosition(Position, Scrolling).X;
    public int WorldY => Origin(Room).Y + SmallRoomScroll.PixelPosition(Position, Scrolling).Y;

    public static (int X, int Y) Origin(byte room) => ((room % 16 - WestRoom % 16) * RoomBackground.Width,
        (room / 16 - WestRoom / 16) * RoomBackground.Height);

    public byte AngleFor(DPad buttons) => _walk.AngleFor(buttons);
    public void Tick(DPad buttons, bool swordHeld = false) => _walk.Tick(buttons, swordHeld);
    public EnemyContact? ApplyEnemyContact(DarknutPatrol darknut, SwordImpact impact = SwordImpact.None)
        => _walk.ApplyEnemyContact(darknut, impact);
    public SwordImpact ResolveSword(LinkSwordArtwork artwork, DarknutPatrol darknut) => _walk.ResolveSword(artwork, darknut);
    public void UpdateWeapon() => _walk.UpdateWeapon();
}
