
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
            bool firstWorker = entity.Npc.Record.SubId > 1 &&
                !_actors.Any(a => a.Npc.Record.SubId > 1);
            _actors.Add(actor);
            actor.Runner = _lanes.StartLane($"Carpenter{entity.Npc.Record.SubId:x2}",
                Database.Commands, actor, Database.Script(entity.ScriptSubid).Entry,
                () =>
                {
                    // native slot $01 runs after the boss and before the first
                    // remaining worker, including partial found-bit masks.
                    if (firstWorker) UpdateBlocker();
                    actor.UpdateNative();
                });
        }
        HasState = _actors.Count != 0 || _blocker is not null;
    }

    public void UpdateFrame()
    {
        if (!HasState) return;
        foreach (var actor in _actors)
            if (actor.Departing && actor.Npc.Active) actor.UpdateDeparture();
        _lanes.AdvanceFrame();
        if (!_actors.Any(a => a.Npc.Record.SubId > 1 && a.Runner.Active)) UpdateBlocker();
        HasState = _lanes.Active || _blocker is not null || _actors.Any(a => a.Departing && a.Npc.Active);
    }

    // enabled bit 7 keeps native animation/gravity alive. interactionRunScript
    // itself freezes its pointer and both counters while a textbox is active.
    public void UpdateDuringDialogueFrame() => UpdateFrame();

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
        // outgoing actors retain their exact last picture during scrolling.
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
