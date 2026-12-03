namespace Oracle.Core;

/// <summary>Coordinate a stair puzzle, side-view reward visit and native upward return.</summary>
public sealed class SideRoomRewardRoute(StairPuzzleWalk puzzle, RoomRewardSession reward)
{
    private readonly SideRoomExit _exit = new();
    public StairPuzzleWalk Puzzle { get; private set; } = puzzle;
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
            if (_exit.Advance() is { } landing)
            {
                Puzzle = Puzzle.Return(landing);
                ReturnedToPuzzle++;
            }
            return;
        }

        var wasOpen = Reward.Text.IsOpen;
        Reward.Tick(input, confirm, directionPressed, frame);
        if (wasOpen || Reward.Text.IsOpen)
            return;

        _exit.Observe(Reward.Walk.Movement, Puzzle.Passage);
    }
}
