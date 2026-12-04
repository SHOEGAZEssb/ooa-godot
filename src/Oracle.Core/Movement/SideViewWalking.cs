namespace Oracle.Core;

/// <summary>Ordinary dry side-view movement on platforms and ladders, independent of room scripts.</summary>
public sealed class SideViewWalking(GroundWalking walking, RoomCollision room, RoomTerrain terrain,
    WalkingPosition start, int facing)
{
    private const byte Ladder = 0x10;
    private const byte LadderTop = 0x90;
    private const byte Ground = 0x30;
    private const int Gravity = 0x24;
    private const int TerminalVelocity = 0x300;
    private int _fallSpeed;

    public WalkingPosition Position { get; internal set; } = start;
    public int Facing { get; private set; } = facing;
    public byte Angle { get; private set; } = 0xff;
    public byte Walls { get; private set; }
    public byte CenterTile { get; private set; }
    public byte LowerTile { get; private set; }
    public bool Climbing { get; private set; }
    public bool Airborne { get; private set; }

    internal void FaceForItem(byte angle) => Facing = LinkWalkPose.FacingFromAngle(Facing, angle);

    /// <summary>Advance the same wall probes and fixed-point movement used by ordinary ground walking.</summary>
    public void Tick(DPad input) => Tick(input, null);

    internal void Tick(DPad input, LinkVitality? vitality)
    {
        CenterTile = terrain.TypeAt(RoomTerrain.TileAt(Position));
        LowerTile = terrain.TypeAt(RoomTerrain.TileAt(Position, yOffset: 8));
        var onLadder = (CenterTile & Ladder) != 0;
        var ladderReachable = ((CenterTile | LowerTile) & Ladder) != 0;
        Walls = walking.ScanWalls(Position, room.Tiles);
        var grounded = (Walls & Ground) != 0;
        Climbing = false;
        if (vitality is not null)
            Position = vitality.ApplySideViewKnockback(walking, Position, Walls, Airborne);
        if (!Airborne && vitality?.Knockback is not > 0)
            Angle = walking.AngleFor(input);

        if (Airborne || (!grounded && !ladderReachable))
        {
            if (grounded || (LowerTile == LadderTop && (Position.Y & 0x800) != 0) ||
                (onLadder && (input & DPad.Up) != 0))
            {
                Land(snap: grounded || LowerTile == LadderTop);
                return;
            }

            Airborne = true;
            Position = Position with { Y = (ushort)(Position.Y + _fallSpeed) };
            _fallSpeed = Math.Min(TerminalVelocity, _fallSpeed + Gravity);
            Walls = walking.ScanWalls(Position, room.Tiles);
            if ((Walls & Ground) != 0)
            {
                Land(snap: true);
                return;
            }

            Angle = HorizontalAngle(Angle);
            Position = walking.StepWithMask(Position, Angle, Walls).Position;
            return;
        }

        if (vitality?.Knockback > 0)
            return;

        // A ladder below the center enables vertical input before the actor
        // enters it. Upward travel from that tile stops at the platform lip.
        if (!ladderReachable)
            Angle = HorizontalAngle(Angle);
        Position = walking.StepWithMask(Position, Angle, Walls).Position;
        if (((Angle + 4) & 31) <= 8 && Angle < 32 && CenterTile == 0 && LowerTile == LadderTop &&
            (Position.Y & 0xf00) < 0x900)
            Position = Position with { Y = (ushort)((Position.Y & 0xf0ff) | 0x900) };

        Climbing = !grounded && onLadder;
        Facing = Climbing && Angle != 0xff ? 0 : LinkWalkPose.FacingFromAngle(Facing, Angle);
    }

    private void Land(bool snap)
    {
        if (snap)
            Position = Position with { Y = (ushort)((Position.Y & 0xf8ff) + 0x100) };
        Airborne = false;
        _fallSpeed = 0;
    }

    internal static byte HorizontalAngle(byte angle) => angle switch
    {
        > 0 and < 16 => 8,
        > 16 and < 32 => 24,
        _ => 0xff,
    };
}
