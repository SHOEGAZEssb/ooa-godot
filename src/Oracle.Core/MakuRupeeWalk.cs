namespace Oracle.Core;

/// <summary>Composes the Maku Road reward interaction with ordinary side-view movement.</summary>
public sealed class MakuRupeeWalk
{
    private static readonly WalkingPosition GroundTestStart = new(0x6800, 0x4900);
    private static readonly WalkingPosition StairLanding = new(0x2800, 0x0800);
    private readonly GroundWalking _walking;
    private readonly RoomCollision _room;
    private readonly RoomTerrain _terrain;
    private readonly WalkingPosition _start;
    private readonly int _facing;

    public MakuRupeeWalk(GroundWalking walking, RoomCollision room, RoomTerrain terrain,
        RupeeRewardCapture capture, bool fromStair = false)
    {
        (_walking, _room, _terrain) = (walking, room, terrain);
        (_start, _facing) = fromStair ? (StairLanding, 2) : (GroundTestStart, 1);
        Movement = new(walking, room, terrain, _start, _facing);
        Camera = RoomCamera.CenterAt(_start, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        Reward = new(capture.Treasure, capture.Amount, initialFlags: fromStair ? (byte)0 : (byte)0x10);
    }

    public SideViewWalking Movement { get; private set; }
    public WalkingPosition Position => Movement.Position;
    public RoomCamera Camera { get; private set; }
    public byte Angle => Reward.TextRequested ? (byte)0xff : Movement.Angle;
    public GroundRupeeReward Reward { get; }

    /// <summary>Move before testing the room reward, and pause movement while its text is open.</summary>
    public void Tick(DPad input)
    {
        if (!Reward.TextRequested)
        {
            Movement.Tick(input);
            Camera = Camera.Follow(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        }
        Reward.Tick(Position);
    }

    /// <summary>Move back to the test entrance without resetting the wallet or room flag.</summary>
    public void Reload()
    {
        Movement = new(_walking, _room, _terrain, _start, _facing);
        Camera = RoomCamera.CenterAt(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        Reward.Reload();
    }
}
