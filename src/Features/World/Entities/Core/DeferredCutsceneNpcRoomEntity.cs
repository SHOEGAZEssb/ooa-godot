namespace Oracles;

/// <summary>Initializes a script-created NPC on its own physical interaction visit.</summary>
internal sealed class DeferredCutsceneNpcRoomEntity(
    NpcCharacter npc, bool talkable, bool solid, byte graphicsHeader, string initialAnimation,
    Action<NpcCharacter>? onInitialize = null, Action<NpcCharacter>? onUpdate = null,
    int? fixedVisibleFlags = null, int? initialVisibleFlags = null,
    Func<NpcCharacter, OracleObjectPosition>? logicalPosition = null,
    Func<NpcCharacter, bool>? alwaysUpdates = null,
    Func<NpcCharacter, TasNpcSlotSnapshot?>? diagnostics = null,
    bool initiallyHidden = false, int initialAnimationUpdates = 0)
    : CutsceneNpcRoomEntity(npc, talkable, solid), INativeInteractionRoomEntity,
      INativeObjectGraphicsInitialization, IFixedRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, ITasNpcSlotState
{
    private bool _initialized;
    public bool NativeInitializationPending => !_initialized;
    internal int NativeState => _initialized ? 1 : 0;
    internal OracleObjectPosition NativeLogicalPosition => _initialized && logicalPosition is not null
        ? logicalPosition(Entity) : OracleObjectPosition.FromPixels(Entity.Position);
    TasNpcSlotSnapshot? ITasNpcSlotState.CaptureNativeNpcSlot() =>
        (_initialized ? diagnostics?.Invoke(Entity) : null) ?? new(NativeState, NativeLogicalPosition, _initialized);
    public bool UpdatesDuringDialogue => !_initialized || alwaysUpdates?.Invoke(Entity) == true;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => _initialized ? null : graphicsHeader;

    public override void Update(double delta, Player player)
    {
        if (!_initialized) return;
        // Fixed objectSetVisibleXX owners retain their source priority and
        // terrain bit; ordinary NPCs continue their relative-priority tail.
        Entity.UpdateNpc(delta, player.Position, initializeVisibility: fixedVisibleFlags is null);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Initialize();
        else if (Entity.Active) onUpdate?.Invoke(Entity); // interactionDelete released the physical slot.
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
