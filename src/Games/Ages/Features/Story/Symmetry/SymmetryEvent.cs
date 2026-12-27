
namespace Oracles;

/// <summary>Independent INTERAC_SYMMETRY_NPC slots; script dispatch runs on each physical interaction.</summary>
internal sealed class SymmetryEvent : RoomCutsceneCommandHost, IRoomEntryEvent,
    ICutsceneCommandHost, IUpdatesDuringDialogueRoomEvent
{
    public override RoomEventContext Context { get; }
    internal SymmetryDatabase Database { get; } = new();
    private readonly List<SymmetryScriptHost> _actors = new();
    private TuniNutRoomEntity? _nut;
    internal Func<int, Action<bool>, bool>? OpenSecretMenu { get; set; }
    public bool RequiresRoomEventUpdate => false;
    public bool MenusDisabled => BlocksGameplay;
    public bool ScreenTransitionsDisabled => BlocksGameplay;
    public bool HasState => _actors.Count != 0;
    public bool BlocksGameplay => InputControlHeld;

    internal void BeginNutPlacement()
    {
        SetDisabledObjects(0x01);
        SetNativeMenuDisabled(0x01);
    }

    public SymmetryEvent(RoomEventContext context) => Context = context;
    public bool Matches(int group, OracleRoomData room) => Context.Entities.EntityAdapters<SymmetryRoomEntity>().Any();
    public void Start(OracleRoomData room)
    {
        Cancel();
        // objectLoading.s:parseObjectData clears $cfc0 before the room's object stream.
        Context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wTmpcfc0, 0);
        _nut = Context.Entities.EntityAdapters<TuniNutRoomEntity>().SingleOrDefault();
        _nut?.Bind(this);
        foreach (var entity in Context.Entities.EntityAdapters<SymmetryRoomEntity>())
        {
            entity.Bind(this);
            if (entity.Npc.Active) _actors.Add(new(this, entity.Npc, entity.Npc.NativeState));
        }
    }
    public void UpdateFrame() { }
    internal void UpdateActor(SymmetryRoomEntity entity) =>
        _actors.Find(actor => ReferenceEquals(actor.Npc, entity.Npc))?.AdvanceFrame();
    internal void RetireActor(SymmetryRoomEntity entity)
    {
        if (_actors.Find(actor => ReferenceEquals(actor.Npc, entity.Npc)) is not { } actor) return;
        actor.Cancel();
        _actors.Remove(actor);
    }
    internal void AdvanceBeforeObjects() => _nut?.AdvancePalette();
    public void UpdateDuringDialogueFrame() => UpdateFrame();
    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (BlocksGameplay || Context.DialogueOpen) return false;
        var actor = _actors.Find(a => ReferenceEquals(a.Npc, npc));
        if (actor is null || !actor.ButtonSensitive || !npc.Active) return false;
        actor.ButtonPressed = true;
        return true;
    }
    public void Cancel()
    {
        Context.Player.CancelNativeForcedMovement(this);
        _nut?.Cancel(Context.Rooms.CurrentRoom);
        _nut = null;
        foreach (var actor in _actors) actor.Cancel();
        _actors.Clear();
        ReleaseInputControl();
    }
}
