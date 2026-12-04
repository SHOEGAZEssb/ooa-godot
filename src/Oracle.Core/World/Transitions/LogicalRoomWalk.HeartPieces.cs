namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly HeartPieceProgression _heartPieces = new();
    public int HeartPieces => _heartPieces.Count;
    public int HeartPieceAwardNumber => _heartPieces.AwardNumber;

    /// <summary>Load the uncombined Pieces of Heart from the session's inventory.</summary>
    public void LoadHeartPieces(int count) => _heartPieces.Load(count);

    /// <summary>Apply award effects when the native textbox publishes the relevant update.</summary>
    public void AdvanceHeartPiecePresentation(int publication, HeartPieceAwardTiming timing)
        => _heartPieces.Advance(publication, timing, Vitality);
}
