namespace Oracles;

internal sealed class Room149BallRoomEntity(Room149Ball ball, Room149FamilyInteraction family)
    : NativeBallRoomEntity(ball, family.UpdateBall), IRoomSaveStateEntity
{
    private FamilyState? _state;
    protected override bool ShowInitializedBall => _state != FamilyState.FatherStone;

    public void RefreshSaveState()
    {
        var state = family.State;
        if (_state == state) return;
        _state = state;
        Entity.SetActive(State != 0 && ShowInitializedBall);
        Entity.Reset();
    }
}
