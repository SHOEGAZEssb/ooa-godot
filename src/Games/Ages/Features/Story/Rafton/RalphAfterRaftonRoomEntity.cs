
namespace Oracles;

internal sealed class RalphAfterRaftonRoomEntity(
    RalphAfterRaftonCharacter ralph)
    : NpcCharacterRoomEntityAdapter(ralph, ralph.SetTransitionDrawOffset),
        IRoomBlocker,
        IOrdinaryNpcEntity, INativeInteractionRoomEntity, IFixedRoomEntity, INativeObjectGraphicsInitialization
{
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
        if (!Entity.Active) Entity.NativeActivationChanged?.Invoke(false);
        else Entity.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => InitializeNative();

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
