
namespace Oracles;

// forestFairy.s:$05-$10 shares forestFairy_initNpcFromData and forestFairy_standardUpdate. State zero selects the table and
// visibility once; later updates never repeat the progression checks.
internal sealed class ForestNpcRoomEntity
    : NpcCharacterRoomEntityAdapter,
        IFixedRoomEntity, IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity,
        INativeInteractionRoomEntity, IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
        INativeObjectGraphicsInitialization, INativeNpcObservationSource
{
    internal ForestNpcRoomEntity(NpcCharacter npc, System.Action<ForestNpcRoomEntity> initializeStory,
        Func<NpcCharacter, bool> shouldShow)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        _initializeStory = initializeStory;
        _shouldShow = shouldShow;
        npc.SetScriptVisible(false);
    }
    private readonly System.Action<ForestNpcRoomEntity> _initializeStory;
    private readonly Func<NpcCharacter, bool> _shouldShow;
    private bool _resolvingInitialization;
    private bool _nativeInitialized;
    public bool NativeInitializationPending => !_nativeInitialized && !Finished;
    public bool GraphicsOnlyOnRoomArrival => false;
    // All these subids test their story predicates before interactionInitGraphics.
    public byte? PendingGraphicsHeader => NativeInitializationPending && _shouldShow(Entity)
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;
    NativeNpcObservation? INativeNpcObservationSource.CaptureNativeNpcSlot() => new(
        _nativeInitialized ? 1 : 0, OracleObjectPosition.FromPixels(Entity.Position),
        _nativeInitialized, ZFixed: _nativeInitialized ? -4 * 256 : 0);
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    internal ForestFairySecretEvent? SecretScript { get; set; }
    private System.Func<bool>? _pendingDialogue;
    public bool TryQueueDialogue(System.Func<bool> tryShowDialogue)
    { _pendingDialogue = tryShowDialogue; return true; }
    public NpcCharacter Npc => Entity;
    public bool RefreshStoryState => _resolvingInitialization;
    public void CompleteStoryInitialization()
    {
        Entity.SetCollisionRadii(4, 4);
        Entity.SetScriptDrawOffset(new Vector2(0, -4));
        // Every placed forest fairy state-zero handler ends in objectSetVisiblec1,
        // and standardUpdate never rewrites those priority/terrain bits.
        Entity.SetFixedDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex, withTerrainEffects: true);
        Entity.ShowInitializedPresentation();
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_nativeInitialized) { InitializeNative(); return; }
        if (!Entity.Active) return;
        if (_pendingDialogue?.Invoke() == true) _pendingDialogue = null;
        SecretScript?.AdvanceObjectFrame();
        Entity.AdvanceAnimationUpdates(1);
        Entity.PreventPlayerPassing(frame.Player);
    }
    private void InitializeNative()
    {
        _resolvingInitialization = true;
        try { _initializeStory(this); }
        finally { _resolvingInitialization = false; }
        _nativeInitialized = true;
        Finished = !Entity.Active;
        if (Finished) SecretScript?.Cancel();
        else Entity.SetScriptVisible(true);
    }
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_nativeInitialized) InitializeNative();
        return Finished ? ScreenTransitionPresentation.Hidden : base.PrepareForScreenTransition(spawns);
    }
    public bool BlocksLink(Vector2 center) => _nativeInitialized && Entity.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) => _nativeInitialized && Entity.CanTalkTo(player) ? Entity : null;
}
