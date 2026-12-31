
namespace Oracles;

internal sealed class RalphAfterRaftonRoomEntity(
    RalphAfterRaftonCharacter ralph)
    : NpcCharacterRoomEntityAdapter(ralph, ralph.SetTransitionDrawOffset),
        IRoomBlocker,
        IOrdinaryNpcEntity, INativeInteractionRoomEntity, IFixedRoomEntity, INativeObjectGraphicsInitialization
{
    private RalphAfterRaftonEvent? _owner;
    internal void Bind(RalphAfterRaftonEvent owner) => _owner = owner;
    private bool _initialized;
    private bool _nativeInitialized;
    public bool NativeInitializationPending => !_nativeInitialized;
    public byte? PendingGraphicsHeader => !_nativeInitialized
        ? InteractionGraphicsHeaders.For(Entity.AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;

    // ralphState0 initializes graphics even if the rope/room flag rejects the actor.
    private void InitializeNative()
    {
        if (_nativeInitialized) return;
        _nativeInitialized = true;
        _owner?.InitializeActor(this);
        if (Entity.Active) Entity.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) InitializeNative();
        else if (Entity.Active) _owner?.AdvanceActorSlot(this);
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNative();
        return base.PrepareForScreenTransition(spawns);
    }

    public NpcCharacter Npc => Entity;
    // ralph.s checks these flags only in state0. orroomflag yields one
    // update before scriptend deletes this initialized actor.
    public bool RefreshStoryState => !_initialized;
    public void CompleteStoryInitialization() => _initialized = true;

    public bool BlocksLink(Vector2 linkCenter) =>
        Entity.BlocksLinkCenter(linkCenter);
}
