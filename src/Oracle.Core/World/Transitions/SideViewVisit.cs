namespace Oracle.Core;

/// <summary>One imported side-view treasure paired with its native text resource.</summary>
public sealed record SideViewRewardAdmission(ScriptedRupeePickup Pickup, NativeTextbox Text);

/// <summary>The native handoff from an accepted top-down stair to the side-view room.</summary>
internal sealed class SideViewDescent
{
    private int _remaining = -1;
    public bool Started => _remaining >= 0;
    public bool Active => _remaining > 0;
    public bool Arrived => _remaining == 0;

    public void Begin() => _remaining = 2;

    /// <summary>Publish arrival once, on the second update after stair contact.</summary>
    public bool Advance() => Active && --_remaining == 0;
}

/// <summary>Advance side-view movement, optional reward and the ordinary upward departure.</summary>
internal sealed class SideViewVisit
{
    private readonly SideRoomExit _exit = new();
    private readonly SideViewStairLink? _stair;
    private readonly SideViewWalking? _ordinaryMovement;

    public SideViewVisit(GroundWalking walking, LogicalRoomGround ground, SideViewStairLink stair,
        SideViewRewardAdmission? admission, byte roomFlags, RupeeWallet wallet, WalkingPosition? source = null)
        : this(walking, ground,
            source is { } departure ? stair.Entrance.LandAt(departure) : stair.Entrance.Position,
            stair.Entrance.Facing, admission, roomFlags, wallet, stair) { }

    internal SideViewVisit(GroundWalking walking, LogicalRoomGround ground, WalkingPosition position, int facing,
        SideViewRewardAdmission? admission, byte roomFlags, RupeeWallet wallet, SideViewStairLink? stair = null)
    {
        _stair = stair;
        if (admission is { } reward)
        {
            var pickup = new GroundRupeeReward(reward.Pickup.Position, reward.Pickup.Treasure.Amount, roomFlags, wallet);
            Reward = new(new(walking, ground.Collision, ground.Terrain, position, facing, pickup), reward.Text);
        }
        else
            _ordinaryMovement = new(walking, ground.Collision, ground.Terrain, position, facing);
    }

    // The isolated native stair replay supplies its pre-existing fixture session.
    internal SideViewVisit(SideViewStairLink stair, RoomRewardSession reward)
    {
        _stair = stair;
        Reward = reward;
        reward.Walk.Reload();
    }

    public RoomRewardSession? Reward { get; }
    public SideViewWalking Movement => Reward?.Walk.Movement ?? _ordinaryMovement!;
    public bool Departing => _exit.Active;
    public int DepartureUpdates => _exit.Updates;
    public WalkingPosition Position => Departing ? _exit.Position : Movement.Position;
    public int Facing => Departing ? (int)ScreenEdge.Up : Movement.Facing;
    public byte Angle => Departing ? (byte)0 : Reward?.Walk.Angle ?? Movement.Angle;

    public DirectRoomLanding? Tick(DPad input, bool confirm, bool directionPressed, int tick, LinkVitality? vitality = null)
    {
        if (Departing)
            return _exit.Advance();
        if (Reward is { } reward)
        {
            var wasOpen = reward.Text.IsOpen;
            reward.Tick(input, confirm, directionPressed, tick, vitality);
            if (wasOpen || reward.Text.IsOpen)
                return null;
        }
        else
            Movement.Tick(input, vitality);
        if (_stair is { } stair)
            _exit.Observe(Movement, stair, vitality?.Knockback > 0);
        return null;
    }
}
