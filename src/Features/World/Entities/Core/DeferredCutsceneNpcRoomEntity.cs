namespace Oracles;

/// <summary>Initializes a script-created NPC on its own physical interaction visit.</summary>
internal sealed class DeferredCutsceneNpcRoomEntity(
    NpcCharacter npc, bool talkable, bool solid, byte graphicsHeader, string initialAnimation,
    Action<NpcCharacter>? onInitialize = null, Action<NpcCharacter>? onUpdate = null)
    : CutsceneNpcRoomEntity(npc, talkable, solid), INativeInteractionRoomEntity,
      INativeObjectGraphicsInitialization, IFixedRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private bool _initialized;
    public bool NativeInitializationPending => !_initialized;
    internal int NativeState => _initialized ? 1 : 0;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => _initialized ? null : graphicsHeader;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Initialize();
        else onUpdate?.Invoke(Entity);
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
        Entity.SetScriptVisible(true);
    }
}
