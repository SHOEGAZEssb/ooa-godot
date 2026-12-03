namespace Oracle.Core;

public enum MakuWarpPhase : byte { Walking, Leaving, Entering }

/// <summary>Ordinary ground walking and the rescued Maku Tree's vertical edge warps.</summary>
public sealed class MakuWalk(GroundWalking walking, RoomCollision tree, RoomCollision lynna)
{
    public const byte TreeRoom = 0x38;
    public const byte TownRoom = 0x48;
    private const int ExitFrames = 16;
    private const int EntryFrames = 28;
    private const ushort CenterX = 0x5000;
    private int _warpTick;

    public byte Room { get; private set; } = TreeRoom;
    public WalkingPosition Position { get; private set; } = new(CenterX, 0x6800);
    public byte Facing { get; private set; } = 2;
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public MakuWarpPhase Phase { get; private set; }
    public int CompletedWarps { get; private set; }
    public WalkingPosition? Respawn { get; private set; }

    /// <summary>Advance one gameplay frame, with automatic input during the edge warp.</summary>
    public void Tick(DPad input)
    {
        if (Phase != MakuWarpPhase.Walking)
        {
            AdvanceWarp();
            return;
        }

        Angle = walking.AngleFor(input);
        var collision = (Room == TreeRoom ? tree : lynna).Tiles;
        AdjacentWalls = walking.ScanWalls(Position, collision);
        Facing = (byte)LinkWalkPose.FacingFromAngle(Facing, Angle);
        if ((Angle & 0x80) != 0)
            return;

        var moved = walking.StepWithMask(Position, Angle, AdjacentWalls);
        var edge = RoomBoundary.Check(Game.Ages, Room, large: false, outdoors: true, moved.Position, Angle, delay: 0);
        if (!GroundWalking.IsOrdinaryGround(edge.Position, collision))
            return;

        Position = edge.Position;
        if ((Room, edge.Request) is (TreeRoom, ScreenEdge.Down) or (TownRoom, ScreenEdge.Up))
        {
            Phase = MakuWarpPhase.Leaving;
            _warpTick = -1;
        }
    }

    private void AdvanceWarp()
    {
        Angle = Room == TreeRoom
            ? Phase == MakuWarpPhase.Leaving ? (byte)16 : (byte)0
            : Phase == MakuWarpPhase.Leaving ? (byte)0 : (byte)16;
        Facing = (byte)(Angle >> 3);
        if (Phase == MakuWarpPhase.Leaving)
        {
            if (++_warpTick == 0)
                return;
            if (_warpTick < ExitFrames)
                WalkOnePixel();
            else
            {
                Phase = MakuWarpPhase.Entering;
                _warpTick = -1;
            }
            return;
        }

        // The first entry update places Link offscreen, centered at X=$50.
        if (_warpTick < 0)
        {
            Room = Room == TreeRoom ? TownRoom : TreeRoom;
            Position = new(CenterX, Room == TownRoom ? (ushort)0xf000 : (ushort)0x8000);
            AdjacentWalls = 0;
            _warpTick = 0;
            return;
        }
        if (++_warpTick < EntryFrames)
        {
            WalkOnePixel();
            return;
        }

        Phase = MakuWarpPhase.Walking;
        Respawn = Position;
        CompletedWarps++;
    }

    private void WalkOnePixel()
        => Position = Position with { Y = unchecked((ushort)(Position.Y + (Angle == 16 ? 0x100 : -0x100))) };
}
