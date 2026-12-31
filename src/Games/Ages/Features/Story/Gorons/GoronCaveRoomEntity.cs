
namespace Oracles;

internal sealed class GoronCaveRoomEntity(NpcCharacter actor, OracleRuntimeState memory, bool interactive = true)
    : RoomEntityAdapter<NpcCharacter>(actor, actor.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity, IRoomEntityLifetime,
        IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization, IFixedRoomEntity, INativeInteractionRoomEntity
{
    internal GoronCaveScriptHost? Host { get; set; }
    private NativeInteractionState? _allocation;
    internal int NativeEnabled => _allocation?[0x40] ?? 0;
    internal bool NativeEnabledKnown => _allocation is not null &&
        Entity.Record.Id is (AgesInteractionId.Goron or AgesInteractionId.GoronElder or
            AgesInteractionId.ShootingGallery or AgesInteractionId.Troy);
    public void BindNativeInteractionSlot(int slot)
    {
        _allocation = new(memory, slot);
        // getFreeInteractionSlot publishes enabled=$01. In particular,
        // restricted scrolling must not inherit bit7 from a prior owner.
        _allocation[0x40] = 1;
        _allocation[0x41] = Entity.Record.Id;
        _allocation[0x42] = Entity.Record.SubId;
        _allocation[0x43] = Entity.Record.Var03;
    }
    public void ReleaseNativeInteractionSlot()
    {
        _allocation?.Clear(); // interactionDelete clears this physical page.
        _allocation = null;
    }
    // $8b:$02 checks FINISHEDGAME in its own visit before graphics.
    // Generic visibility can hide it earlier, but may not retire that slot.
    private bool IsPostgameElder => Entity.Record is { Id: AgesInteractionId.GoronElder, SubId: 2 };
    public bool NativeInitializationPending => Host is { Initialized: false } ||
        interactive && IsPostgameElder && Host is null;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => Host?.Update(); // native interaction scheduler admits this physical slot, including destination visits.
    // goron_initGraphics loads the base header even when its state-zero
    // script immediately deletes. The invisible dance-jump helper is exempt.
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => interactive && Host is { Initialized: false } &&
        Entity.Record is not { Id: AgesInteractionId.Goron, SubId: 2 } &&
        Host is not { RejectPostgameElder: true }
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // updateInteractions dispatches state zero during scrolling. The Goron
        // handlers run their initial script (including deletion/pose selection)
        // before freezing in state one. Effects are initialized by their owner.
        if(interactive && Host is null)
            throw new InvalidOperationException($"Goron ${Entity.Record.Id:x2}:${Entity.Record.SubId:x2} has no script owner during scroll preload.");
        Host?.Initialize();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public NpcCharacter Npc => Entity;
    public bool Finished => !Entity.Active && !(IsPostgameElder && NativeInitializationPending);
    // interactionAnimateAsNpc / npcFaceLinkAndAnimate resolve contact after
    // Link's fixed-point movement, not as a pre-movement obstacle.
    public bool BlocksBeforeInteractions => false;
    public bool BlocksLink(Vector2 position) => interactive && Entity.ScriptButtonSensitive && Entity.BlocksLinkCenter(position);
    public NpcCharacter? FindTalkTarget(Player player) => interactive && Entity.CanTalkTo(player) ? Entity : null;
}
