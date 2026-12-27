
namespace Oracles;

/// <summary>Room $0:$25's independently scheduled INTERAC_CARPENTER scripts.</summary>
internal sealed class CarpenterEvent : RoomCutsceneCommandHost, IRoomEntryEvent, ICutsceneCommandHost,
    IUpdatesDuringDialogueRoomEvent
{
    public override RoomEventContext Context { get; }
    internal CarpenterDatabase Database { get; } = new();
    private readonly CutsceneCommandLaneScheduler _lanes;
    private readonly List<CarpenterScriptHost> _actors = new();
    private CarpenterRoomEntity? _blocker;
    public bool RequiresRoomEventUpdate => false;
    public bool RetainsOutgoingState => Context.Entities.OutgoingEntities<NpcCharacter>().Any(npc =>
        ReferenceEquals(_blocker?.Npc, npc) || _actors.Any(actor => ReferenceEquals(actor.Npc, npc)));
    public bool ScreenTransitionsDisabled => BlocksGameplay;
    public bool HasState { get; private set; }
    public bool BlocksGameplay => InputControlHeld;
    public bool MenusDisabled => Context.Entities.RuntimeState.ReadField("wMenuDisabled") != 0;

    public CarpenterEvent(RoomEventContext context)
    {
        Context = context;
        _lanes = new(this);
    }

    public bool Matches(int group, OracleRoomData room) => group == 0 &&
        Context.Entities.EntityAdapters<CarpenterRoomEntity>().Any();

    public void Start(OracleRoomData room)
    {
        Cancel();
        foreach (var entity in Context.Entities.EntityAdapters<CarpenterRoomEntity>())
        {
            if (!entity.Npc.Active) continue;
            entity.BindEvent(this);
            if (entity.Npc.Record.SubId == 1)
            {
                _blocker = entity;
                continue;
            }
            var actor = new CarpenterScriptHost(this, entity);
            _actors.Add(actor);
            actor.Runner = _lanes.StartLane(actor.LaneName,
                Database.Commands, actor, Database.Script(entity.ScriptSubid).Entry,
                actor.UpdateNative, entity.NativeSlot);
        }
        HasState = _actors.Count != 0 || _blocker is not null;
    }

    // The physical interaction owns the handler visit and native script
    // counter. The room event only coordinates shared cutscene resources.
    internal void UpdateActor(CarpenterRoomEntity entity)
    {
        if (ReferenceEquals(entity, _blocker)) UpdateBlocker();
        else if (_actors.Find(actor => ReferenceEquals(actor.Npc, entity.Npc)) is { } actor)
        {
            if (actor.Departing && actor.Npc.Active) actor.UpdateDeparture();
            else if (actor.Runner.Active) _lanes.AdvanceLane(actor.LaneName);
        }
        RefreshState();
    }

    internal void RetireActor(CarpenterRoomEntity entity)
    {
        if (ReferenceEquals(_blocker, entity)) _blocker = null;
        if (_actors.Find(actor => ReferenceEquals(actor.Npc, entity.Npc)) is { } actor)
        {
            _lanes.StopLane(actor.LaneName);
            _actors.Remove(actor);
        }
        RefreshState();
    }

    private void RefreshState() => HasState = _lanes.Active || _blocker is not null ||
        _actors.Any(a => a.Departing && a.Npc.Active);

    public void UpdateFrame() => RefreshState();
    public void UpdateDuringDialogueFrame() => RefreshState();

    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (!HasState || BlocksGameplay || Context.DialogueOpen) return false;
        var actor = _actors.Find(a => ReferenceEquals(a.Npc, npc));
        if (actor is null || !actor.ButtonSensitive || !npc.Active) return false;
        actor.ButtonPressed = true;
        return true;
    }

    public void Cancel()
    {
        ReleaseInputControl();
        _lanes.Clear();
        // Native outgoing actors keep their lanes until the physical slot retires.
        _actors.Clear();
        _blocker = null;
        HasState = false;
    }

    internal int SearchState
    {
        get => Context.Entities.RuntimeState.ReadWramByte(Database.Constant("state-address"));
        set => Context.Entities.RuntimeState.SetWramByte(Database.Constant("state-address"), checked((byte)value));
    }

    internal void BuildColumn(int position)
    {
        SetTile(position, Database.Constant("bridge-top"));
        SetTile(position + 0x10, Database.Constant("bridge-bottom"));
        SearchState = (SearchState + 1) & 0xff;
        Context.Sound.PlaySound(Database.Constant("bridge-sound"));
    }

    internal bool ReturnWorker(int subid)
    {
        int address = Database.Constant("found-address");
        int found = Context.Entities.RuntimeState.ReadWramByte(address) | (1 << (subid & 15));
        Context.Entities.RuntimeState.SetWramByte(address, (byte)found);
        if (found == Database.Constant("found-mask"))
        {
            // carpenter.s's last worker tails into setWarpDestVariables,
            // leaving INTERAC $9a allocated and control disabled until reload.
            Context.Transitions.RequestNativeFadeOutWarp(
                new Warp(0, Context.Rooms.CurrentRoom.Id, -1, 0, 0, 0,
                    Database.Constant("return-room"), Database.Constant("return-position"), 0, WarpDestinationTransition.Basic));
            return true;
        }
        SetInputEnabled(true);
        SetMenuEnabled(true);
        return false;
    }

    private void UpdateBlocker()
    {
        if (_blocker is null || SearchState != 0x0b) return;
        SetTile(Database.Constant("blocker-position"), Database.Constant("blocker-tile"));
        _blocker.Npc.SetActive(false);
        _blocker = null;
    }

    private void SetTile(int position, int tile) => Context.Rooms.CurrentRoom.SetPositionTileAndCollision(
        new Vector2((position & 15) * 16 + 8, (position >> 4) * 16 + 8),
        checked((byte)tile), null, Context.AnimationTick());
}
