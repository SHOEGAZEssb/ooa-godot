
namespace Oracles;

// the encounter host drives $31:$00. Keep its placed allocation until its
// native visit even when room-entry predicates already hide the presenter.
internal sealed class ImpaEncounterRoomEntity(NpcCharacter npc, ImpaIntroEvent encounter)
    : RoomEntityAdapter<NpcCharacter>(npc, npc.SetTransitionDrawOffset, NativeObjectPool.Interaction), INativeInteractionRoomEntity,
      IFixedRoomEntity, IVariableRoomEntity, IRoomEntityLifetime, IRoomBlocker, ITalkTarget,
      IOrdinaryNpcEntity, IScreenTransitionPreloadRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization, INativeNpcObservationSource,
      INativeLinkFollower, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private bool _initialized;
    private bool _positionInitialized;
    internal int State => _initialized ? 1 : 0;
    NativeNpcObservation? INativeNpcObservationSource.CaptureNativeNpcSlot()
    {
        bool ownsActor = ReferenceEquals(encounter.Actor, Entity);
        var follower = _initialized && ownsActor ? encounter.NativeFollowerAnimationState : null;
        return new(State, !_initialized ? OracleObjectPosition.FromPixels(Entity.Position)
                : ownsActor ? OracleObjectPosition.FromPixels(encounter.PreciseActorPosition) : null,
            _initialized, ZFixed: !_initialized ? 0 : ownsActor ? encounter.NativeActorZFixed : null,
            Enabled: ownsActor ? encounter.NativeActorEnabled(this) : null,
            Direction: follower?.Direction, Var37: follower?.Y, Var38: follower?.X, Var39: follower?.AnimationDirection);
    }
    public bool NativeInitializationPending => !_initialized && !Finished;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader =>
        NativeInitializationPending ? encounter.Database.ImpaGraphicsHeader : null;
    public bool Finished { get; private set; }
    public NpcCharacter Npc => Entity;
    public bool RefreshStoryState => !encounter.Following || !ReferenceEquals(encounter.Actor, Entity);
    public bool RefreshPosition => !_positionInitialized;
    public bool UpdatesDuringDialogue => !_initialized || encounter.FollowingSlotActive;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public void CompleteStoryInitialization() => _positionInitialized = true;
    public bool BlocksLink(Vector2 center) => Entity.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) => Entity.CanTalkTo(player) ? Entity : null;
    public void Update(double delta, Player player)
    {
        encounter.ConfigureScriptAnimationRate(Entity);
        Entity.UpdateNpc(delta, player.Position, initializeVisibility: false);
    }
    private void Dispatch()
    {
        if (_initialized) return;
        _initialized = true;
        Finished = !Entity.Active;
        if (!Finished) encounter.InitializeEncounterInteraction();
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Dispatch();
        else if (encounter.FollowingSlotActive && ReferenceEquals(encounter.Actor, Entity))
            encounter.UpdateFollowerAnimation(frame.Player);
        else
            encounter.AdvancePossessionAnimationAdmission(Entity);
    }
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);
    public void UpdateFollowingLink(Player player) => encounter.AdvanceFollowerPath(player);
    public void ReleaseNativeInteractionSlot() => encounter.ReleaseFollower(Entity);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { Dispatch(); return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden; }
}
