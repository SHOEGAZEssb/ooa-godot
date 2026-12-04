namespace Oracle.Core;

/// <summary>Composes a floor reward with ordinary side-view movement and a persistent room visit.</summary>
public sealed class SideRoomRewardWalk
{
    private readonly GroundWalking _walking;
    private readonly RoomCollision _room;
    private readonly RoomTerrain _terrain;
    private readonly WalkingPosition _start;
    private readonly int _facing;

    public SideRoomRewardWalk(GroundWalking walking, RoomCollision room, RoomTerrain terrain,
        WalkingPosition start, int facing, GroundRupeeReward reward)
    {
        (_walking, _room, _terrain) = (walking, room, terrain);
        (_start, _facing) = (start, facing);
        Movement = new(walking, room, terrain, _start, _facing);
        Camera = RoomCamera.CenterAt(_start, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        Reward = reward;
    }

    public SideViewWalking Movement { get; private set; }
    public WalkingPosition Position => Movement.Position;
    public RoomCamera Camera { get; private set; }
    public byte Angle => Reward.TextRequested ? (byte)0xff : Movement.Angle;
    public GroundRupeeReward Reward { get; }

    /// <summary>Move before testing the room reward, and pause movement while its text is open.</summary>
    public void Tick(DPad input) => Tick(input, null);

    internal void Tick(DPad input, LinkVitality? vitality)
    {
        var moving = !Reward.TextRequested;
        if (moving)
            Movement.Tick(input, vitality);
        Reward.Tick(Position);
        if (moving && !Reward.TextRequested)
            Camera = Camera.Follow(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
    }

    /// <summary>Move back to the test entrance without resetting the wallet or room flag.</summary>
    public void Reload()
    {
        Movement = new(_walking, _room, _terrain, _start, _facing);
        Camera = RoomCamera.CenterAt(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        Reward.Reload();
    }
}
