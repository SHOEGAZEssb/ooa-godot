
namespace Oracles;

internal sealed class Room149NpcRoomEntity(
    NpcCharacter npc,
    Room149FamilyInteraction family,
    Action<NpcCharacter, RoomEntityFrame> updateFrame,
    Action? createBall)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset),
        IFixedRoomEntity, IRoomBlocker, ITalkTarget, IRoomSaveStateEntity,
        INativeInteractionRoomEntity, INativeObjectGraphicsInitialization
{
    private FamilyState? _state;
    private bool _ballAttempted;
    private bool _initialized;
    public bool NativeInitializationPending => !_initialized;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(Entity.AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;

    private void InitializeNative()
    {
        if (_initialized) return;
        _initialized = true;
        // The three source state-zero paths admit their graphics with
        // terrain priority; the later family movement tail adjusts it.
        Entity.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        InitializeBall();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        bool first = !_initialized;
        InitializeNative();
        // Boy/villager state0 loads the script, then returns. The
        // observer has its own init-and-dispatch handler.
        if (first && Entity.Record.Id is 0x3c or 0x3a) return;
        updateFrame(Entity, frame);
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNative();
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
