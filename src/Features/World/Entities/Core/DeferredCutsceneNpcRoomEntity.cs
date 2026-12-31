namespace Oracles;

/// <summary>Initializes a script-created NPC on its own physical interaction visit.</summary>
internal sealed class DeferredCutsceneNpcRoomEntity(
    NpcCharacter npc, OracleRuntimeState memory, bool talkable, bool solid, byte graphicsHeader, string initialAnimation,
    Action<NpcCharacter>? onInitialize = null, Action<NpcCharacter>? onUpdate = null,
    int? fixedVisibleFlags = null, int? initialVisibleFlags = null,
    Func<NpcCharacter, OracleObjectPosition>? logicalPosition = null,
    Func<NpcCharacter, TasNpcSlotSnapshot?>? diagnostics = null,
    bool initiallyHidden = false, int initialAnimationUpdates = 0, bool updateAtNativeVisit = false)
    : CutsceneNpcRoomEntity(npc, talkable, solid), INativeInteractionRoomEntity,
      INativeObjectGraphicsInitialization, IFixedRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, ITasNpcSlotState
{
    private bool _initialized;
    private NativeInteractionState? _allocation;
    internal bool HasNativeAllocation => _allocation is not null;
    internal bool NativeAlwaysUpdates => _allocation is { } allocation && (allocation[0x40] & 0x80) != 0;
    bool INativeInteractionSlotBinding.ReleaseBindingOnNpcDeactivation => true;

    public void BindNativeInteractionSlot(int slot)
    {
        if (_allocation is not null)
            throw new InvalidOperationException("Deferred interaction already owns a native allocation.");
        _allocation = new(memory, slot);
        // getFreeInteractionSlot sets enabled=$01. The source stream or
        // script then fills identity; other inactive-byte aliases survive.
        _allocation[0x40] = 1;
        _allocation[0x41] = Entity.Record.Id;
        _allocation[0x42] = Entity.Record.SubId;
        _allocation[0x43] = Entity.Record.Var03;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _allocation?.Clear();
        _allocation = null; // later disposal must not clear a new owner.
    }

    internal void SetNativeAlwaysUpdate(bool enabled)
    {
        if (_allocation is null)
            throw new InvalidOperationException("The deferred interaction has no allocated native enabled byte.");
        int prior = _allocation[0x40];
        _allocation[0x40] = enabled ? prior | 0x80 : prior & 0x7f;
    }
    public bool NativeInitializationPending => !_initialized;
    internal int NativeState => _initialized ? 1 : 0;
    internal OracleObjectPosition NativeLogicalPosition => _initialized && logicalPosition is not null
        ? logicalPosition(Entity) : OracleObjectPosition.FromPixels(Entity.Position);
    TasNpcSlotSnapshot? ITasNpcSlotState.CaptureNativeNpcSlot()
    {
        var snapshot = (_initialized ? diagnostics?.Invoke(Entity) : null) ??
            new TasNpcSlotSnapshot(NativeState, NativeLogicalPosition, _initialized);
        return snapshot with { Enabled = _allocation?[0x40] };
    }
    public bool UpdatesDuringDialogue => !_initialized || NativeAlwaysUpdates;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => _initialized ? null : graphicsHeader;

    public override void Update(double delta, Player player)
    {
        if (!_initialized || updateAtNativeVisit) return;
        UpdatePresentation(delta, player);
    }

    private void UpdatePresentation(double delta, Player player)
    {
        // Fixed objectSetVisibleXX owners retain their source priority and
        // terrain bit; ordinary NPCs continue their relative-priority tail.
        Entity.UpdateNpc(delta, player.Position, initializeVisibility: fixedVisibleFlags is null);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Initialize();
        else if (Entity.Active)
        {
            // A linked child may precede this parent in the live slot walk.
            // Source handlers that expose animParameter to other objects
            // advance it on their own admitted visit, not the variable pass.
            if (updateAtNativeVisit) UpdatePresentation(FixedUpdateClock.UpdateDelta, frame.Player);
            onUpdate?.Invoke(Entity);
        } // interactionDelete released the physical slot.
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        onInitialize?.Invoke(Entity);
        Entity.SetScriptAnimation(initialAnimation);
        if (fixedVisibleFlags is int fixedFlags)
            Entity.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(fixedFlags), (fixedFlags & 0x40) != 0);
        else if (initialVisibleFlags is int initialFlags)
            Entity.SetExplicitDrawPriority(ObjectDrawPriority.FromVisible(initialFlags), (initialFlags & 0x40) != 0);
        Entity.SetScriptVisible(!initiallyHidden);
        if (initiallyHidden) Entity.ClearNativeVisibility();
        Entity.AdvanceAnimationUpdates(initialAnimationUpdates);
    }
}
