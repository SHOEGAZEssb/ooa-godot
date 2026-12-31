namespace Oracles;

// palace Zoras reselect their text in state 1. Ocean Zoras retain the
// pollution text selected in state 0. Both run the same generic script.
internal sealed class ZoraNpcRoomEntity(NpcCharacter actor)
    : NpcRoomEntity(actor, initializeStoryOnce: false), IOrdinaryNpcEntity,
      IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private bool _storyInitialized;
    public override bool RefreshStoryState => !_storyInitialized || Entity.BaseRecord.SubId < 0x0a;
    public override bool RefreshVisibility => !_storyInitialized;
    public override void CompleteStoryInitialization() => _storyInitialized = true;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        Entity.ClearFixedDrawPriority();
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) => Entity.FaceLinkAndAnimateOneUpdate(frame.Player);
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, Array.Empty<RoomEntitySpawn>());
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        PreparePresentation(Entity);
}
