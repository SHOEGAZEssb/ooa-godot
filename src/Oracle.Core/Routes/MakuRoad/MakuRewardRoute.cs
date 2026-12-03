namespace Oracle.Core;

/// <summary>Room admission between the past Maku Road puzzle and its side-view reward chamber.</summary>
public sealed class MakuRewardRoute(GroundWalking walking, RoomCollision puzzleCollision, RoomTerrain puzzleTerrain,
    MakuPushWalk puzzle, RoomRewardSession reward)
{
    private static readonly WalkingPosition ReturnLanding = new(0xa800, 0x1800);
    private readonly SideRoomExit _exit = new();
    public MakuPushWalk Puzzle { get; private set; } = puzzle;
    public RoomRewardSession Reward { get; } = reward;
    public bool InRewardRoom => Puzzle.InRewardRoom;
    public int WalkOffUpdates => _exit.Updates;
    public int ReturnedToPuzzle { get; private set; }
    public WalkingPosition Position => _exit.Active
        ? _exit.Position
        : InRewardRoom ? Reward.Walk.Position : Puzzle.Position;

    public void Tick(DPad input, bool confirm, bool directionPressed, int frame)
    {
        if (!InRewardRoom)
        {
            Puzzle.Tick(input);
            if (Puzzle.InRewardRoom)
                Reward.Walk.Reload();
            return;
        }

        if (_exit.Active)
        {
            if (_exit.Advance())
            {
                Puzzle = new MakuPushWalk(walking, puzzleCollision, puzzleTerrain,
                    ReturnLanding, returnedFromReward: true);
                ReturnedToPuzzle++;
            }
            return;
        }

        var wasOpen = Reward.Text.IsOpen;
        Reward.Tick(input, confirm, directionPressed, frame);
        if (wasOpen || Reward.Text.IsOpen)
            return;

        _exit.Observe(Reward.Walk.Movement, Game.Ages, room: 5, large: true);
    }
}
