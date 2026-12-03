namespace Oracle.Core;

/// <summary>Room admission between the past Maku Road puzzle and its side-view reward chamber.</summary>
public sealed class MakuRewardRoute(GroundWalking walking, RoomCollision puzzleCollision, RoomTerrain puzzleTerrain,
    MakuPushWalk puzzle, RoomRewardSession reward)
{
    private static readonly WalkingPosition ReturnLanding = new(0xa800, 0x1800);
    private WalkingPosition _exitStart;
    public MakuPushWalk Puzzle { get; private set; } = puzzle;
    public RoomRewardSession Reward { get; } = reward;
    public bool InRewardRoom => Puzzle.InRewardRoom;
    public int WalkOffUpdates { get; private set; }
    public int ReturnedToPuzzle { get; private set; }
    public WalkingPosition Position => WalkOffUpdates is > 0
        ? VerticalWarpWalk.SourcePosition(_exitStart, WalkOffUpdates - 1, angle: 0)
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

        if (WalkOffUpdates != 0)
        {
            // Counter 1 represents the request; the 17 source updates start next tick.
            if (++WalkOffUpdates > VerticalWarpWalk.SourceUpdates + 1)
            {
                Puzzle = new MakuPushWalk(walking, puzzleCollision, puzzleTerrain,
                    ReturnLanding, returnedFromReward: true);
                WalkOffUpdates = 0;
                ReturnedToPuzzle++;
            }
            return;
        }

        var wasOpen = Reward.Text.IsOpen;
        Reward.Tick(input, confirm, directionPressed, frame);
        if (wasOpen || Reward.Text.IsOpen)
            return;

        var movement = Reward.Walk.Movement;
        var edge = RoomBoundary.Check(Game.Ages, room: 5, large: true, outdoors: false,
            movement.Position, movement.Angle, delay: 0, disabled: movement.Airborne);
        movement.Position = edge.Position;
        if (edge.Request == ScreenEdge.Up)
        {
            WalkOffUpdates = 1;
            _exitStart = edge.Position;
        }
    }
}
