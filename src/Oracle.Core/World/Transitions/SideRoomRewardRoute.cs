namespace Oracle.Core;

/// <summary>Coordinate a stair puzzle, side-view reward visit and native upward return.</summary>
public sealed class SideRoomRewardRoute(StairPuzzleWalk puzzle, RoomRewardSession reward)
{
    private SideViewVisit? _visit;
    public StairPuzzleWalk Puzzle { get; private set; } = puzzle;
    public RoomRewardSession Reward { get; } = reward;
    public bool InRewardRoom => Puzzle.InRewardRoom;
    public int WalkOffUpdates => _visit?.DepartureUpdates ?? 0;
    public int ReturnedToPuzzle { get; private set; }
    public WalkingPosition Position => _visit?.Position ?? Puzzle.Position;

    public void Tick(DPad input, bool confirm, bool directionPressed, int frame)
    {
        if (!InRewardRoom)
        {
            Puzzle.Tick(input);
            if (Puzzle.InRewardRoom)
                _visit = new(Puzzle.Passage, Reward);
            return;
        }

        var visit = _visit ??= new(Puzzle.Passage, Reward);
        if (visit.Tick(input, confirm, directionPressed, frame) is { } landing)
        {
            _visit = null;
            Puzzle = Puzzle.Return(landing);
            ReturnedToPuzzle++;
        }
    }
}
