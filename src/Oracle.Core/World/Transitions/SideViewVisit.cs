namespace Oracle.Core;

/// <summary>Advance side-view movement and its ordinary upward departure without a top-down actor.</summary>
internal sealed class SideViewVisit(GroundWalking walking, LogicalRoomGround ground, SideViewStairLink stair)
{
    private readonly SideRoomExit _exit = new();
    public SideViewWalking Movement { get; } = new(walking, ground.Collision, ground.Terrain,
        stair.Entrance.Position, stair.Entrance.Facing);
    public bool Departing => _exit.Active;
    public WalkingPosition Position => Departing ? _exit.Position : Movement.Position;
    public int Facing => Departing ? (int)ScreenEdge.Up : Movement.Facing;
    public byte Angle => Departing ? (byte)0 : Movement.Angle;

    public DirectRoomLanding? Tick(DPad input)
    {
        if (Departing)
            return _exit.Advance();
        Movement.Tick(input);
        _exit.Observe(Movement, stair);
        return null;
    }
}
