
namespace Oracles;

internal sealed class Room149NpcRoomEntity(
    NpcCharacter npc,
    Room149FamilyInteraction family,
    Action<NpcCharacter, RoomEntityFrame> updateFrame,
    Action? createBall)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset),
        IFixedRoomEntity, IRoomBlocker, ITalkTarget, IRoomSaveStateEntity
{
    private FamilyState? _state;
    private bool _ballAttempted;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        InitializeBall();
        updateFrame(Entity, frame);
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeBall();
        return base.PrepareForScreenTransition(spawns);
    }

    private void InitializeBall()
    {
        if (_ballAttempted || createBall is null || family.State == FamilyState.FatherStone) return;
        _ballAttempted = true;
        createBall();
    }

    public bool BlocksLink(Vector2 linkCenter) =>
        Entity.BlocksLinkCenter(linkCenter);

    public NpcCharacter? FindTalkTarget(Player player) =>
        Entity.CanTalkTo(player) ? Entity : null;

    public void RefreshSaveState()
    {
        var state = family.State;
        if (_state == state) return;
        _state = state;
        family.ApplyNpcState(Entity, state);
    }
}
