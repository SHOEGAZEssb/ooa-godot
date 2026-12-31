namespace Oracles;

/// <summary>
/// A placed event actor that evaluates its imported admission predicate on
/// its native state-zero visit, not when the room object stream is parsed.
/// The managed actor may remain for its event host after slot retirement.
/// </summary>
internal sealed class ConditionalEventOwnedNpcRoomEntity(NpcCharacter npc)
    : EventOwnedNpcRoomEntity(npc), INativeInteractionRoomEntity, IFixedRoomEntity
{
    private bool _initialized;
    public bool NativeInitializationPending => !_initialized;
    internal Action<NpcCharacter>? OnAdmittedInitialization { private get; init; }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Initialize();

    public override ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return base.PrepareForScreenTransition(spawns);
    }

    private void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        RetainInitializedVisibility();
        if (!Npc.Active) Npc.NativeActivationChanged?.Invoke(false);
        else OnAdmittedInitialization?.Invoke(Npc);
    }
}
