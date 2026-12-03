namespace Oracle.Core;

/// <summary>Grounded walking segment of the original sidescrolling Maku Road reward chamber.</summary>
public sealed class MakuRupeeWalk(GroundWalking walking, RoomCollision room, RupeeRewardCapture capture)
{
    private static readonly WalkingPosition Arrival = new(0x6800, 0x4900);
    public WalkingPosition Position { get; private set; } = Arrival;
    public RoomCamera Camera { get; private set; } = RoomCamera.CenterAt(Arrival, MakuPathWalk.Width, MakuPathWalk.Height);
    public byte Angle { get; private set; } = 0xff;
    public GroundRupeeReward Reward { get; } = new(capture.Treasure, capture.Amount, initialFlags: 0x10);

    /// <summary>Advance the floor approach and its original-order room reward.</summary>
    public void Tick(DPad input)
    {
        Angle = 0xff;
        if (!Reward.TextRequested)
        {
            // This fixture plays the dry horizontal approach only. Other
            // sidescrolling movement modes are not implemented here.
            var horizontal = input & (DPad.Left | DPad.Right);
            Angle = walking.AngleFor(horizontal);
            var delta = Angle switch { 8 => 1, 24 => -1, _ => 0 };
            if (delta != 0)
            {
                var x = Position.X >> 8;
                var y = Position.Y >> 8;
                var front = x + delta * 6;
                if (front is >= 0 and < MakuPathWalk.Width &&
                    !walking.BlocksProbe(room.Tiles[(y & 0xf0) | (front >> 4)], front, y))
                    Position = Position with { X = (ushort)(Position.X + delta * 256) };
            }
            Camera = Camera.Follow(Position, MakuPathWalk.Width, MakuPathWalk.Height);
        }
        Reward.Tick(Position);
    }

    /// <summary>Move back to the fixture entrance without resetting the wallet or room flag.</summary>
    public void Reload()
    {
        Position = Arrival;
        Camera = RoomCamera.CenterAt(Arrival, MakuPathWalk.Width, MakuPathWalk.Height);
        Angle = 0xff;
        Reward.Reload();
    }
}
