namespace Oracle.Core;

/// <summary>One imported side-view treasure paired with its native text resource.</summary>
public sealed record SideViewRewardAdmission(ScriptedRupeePickup Pickup, NativeTextbox Text);

/// <summary>Advance side-view movement, optional reward and the ordinary upward departure.</summary>
internal sealed class SideViewVisit
{
    private readonly SideRoomExit _exit = new();
    private readonly SideViewStairLink _stair;

    public SideViewVisit(GroundWalking walking, LogicalRoomGround ground, SideViewStairLink stair,
        SideViewRewardAdmission? admission, byte roomFlags, RupeeWallet wallet)
    {
        _stair = stair;
        if (admission is { } reward)
        {
            var pickup = new GroundRupeeReward(reward.Pickup.Position, reward.Pickup.Treasure.Amount, roomFlags, wallet);
            Reward = new(new(walking, ground.Collision, ground.Terrain, stair.Entrance.Position, stair.Entrance.Facing, pickup),
                reward.Text);
        }
        Movement = Reward?.Walk.Movement ?? new(walking, ground.Collision, ground.Terrain,
            stair.Entrance.Position, stair.Entrance.Facing);
    }

    public RoomRewardSession? Reward { get; }
    public SideViewWalking Movement { get; }
    public bool Departing => _exit.Active;
    public WalkingPosition Position => Departing ? _exit.Position : Movement.Position;
    public int Facing => Departing ? (int)ScreenEdge.Up : Movement.Facing;
    public byte Angle => Departing ? (byte)0 : Reward?.Walk.Angle ?? Movement.Angle;

    public DirectRoomLanding? Tick(DPad input, bool confirm, bool directionPressed, int tick)
    {
        if (Departing)
            return _exit.Advance();
        if (Reward is { } reward)
        {
            var wasOpen = reward.Text.IsOpen;
            reward.Tick(input, confirm, directionPressed, tick);
            if (wasOpen || reward.Text.IsOpen)
                return null;
        }
        else
            Movement.Tick(input);
        _exit.Observe(Movement, _stair);
        return null;
    }
}
