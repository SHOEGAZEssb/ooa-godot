
namespace Oracles;

/// <summary>Runs Ralph's one-shot portal departure in room $0:$39.</summary>
internal sealed class RalphPortalEvent :
    RoomCutsceneCommandHost, IRoomEntryEvent, ICutsceneCommandHost
{
    private readonly RoomEventContext _context;
    private readonly RalphPortalEventDatabase _database = new();
    private readonly RalphPortalEventRecord _record;
    private CutsceneCommandRunner _runner;
    private NativeEventScriptNpcRoomEntity? _entity;
    private NpcCharacter? _ralph;
    private bool _initializationPending;
    private bool _flickering;

    public RalphPortalEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _runner = new CutsceneCommandRunner(this);
        if (_record.GlobalFlag != AgesGlobalFlag.RalphEnteredPortal)
        {
            throw new InvalidOperationException(
                $"Ralph portal event uses global flag ${_record.GlobalFlag:x2}, expected $40.");
        }
    }

    public bool HasState => _initializationPending || _runner.Active;
    public bool BlocksGameplay => false;
    public bool RequiresRoomEventUpdate => false;
    internal bool InitializationPending => _initializationPending;
    internal bool Flickering => _flickering;
    internal int Counter => _runner.Counter;
    internal bool Completed => _context.Rooms.SaveData.HasGlobalFlag(_record.GlobalFlag);

    public bool Matches(int group, OracleRoomData room) =>
        group == _record.Group && room.Id == _record.Room;

    public void Start()
    {
        _runner.Clear();
        _initializationPending = false;
        _flickering = false;
        _ralph = _context.RequireNpc(
            _record.Group,
            _record.Room,
            _record.InteractionId,
            _record.SubId,
            "INTERAC_RALPH");

        _initializationPending = true;
        _entity = new NativeEventScriptNpcRoomEntity(_ralph, _context.Entities.RuntimeState, _context.Player,
            () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.Ralph, 0x0d),
            InitializeActor, AdvanceActor);
        _context.Entities.ReplaceEventOwnedNpc(_ralph, _entity);
    }

    void IRoomEntryEvent.Start(OracleRoomData _) => Start();

    public void UpdateFrame() { }

    internal bool InitializeActor(NativeEventScriptNpcRoomEntity actor)
    {
        _initializationPending = false;
        // ralph.s:@initSubid0d and the source script's one-shot flag branch
        // reject only on the physical state-zero dispatch.
        if (Completed || _context.Transitions.ScreenEntryDirection !=
            DirectionFromOriginalValue(_record.EntryDirection))
        {
            actor.Delete();
            return false;
        }

        _runner = new CutsceneCommandRunner(this, actor.Npc.NativeState);
        actor.Npc.SetScriptAnimation(actor.Npc.Record.DownAnimation);
        actor.Npc.SetAnimationRate(0);
        actor.Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex, withTerrainEffects: true);
        _runner.Start(_database.Commands);
        return true;
    }

    internal void AdvanceActor(NativeEventScriptNpcRoomEntity actor)
    {
        if (_runner.Active) _runner.AdvanceFrame();
        if (!actor.Finished && actor.ReadByte(0x7f) == 0) actor.Npc.AdvanceAnimationUpdates(1);
    }

    public void Cancel()
    {
        _ralph = null;
        _entity = null;
        _runner.Clear();
        _initializationPending = false;
        _flickering = false;
        EventResources.UnlockInput();
    }

    public override RoomEventContext Context => _context;
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == "Ralph";

    public override void ShowText(int textId, string message) =>
        _context.ShowDialogue(message, sourceTextId: textId);

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        RequireRalph(actor).SetScriptAnimation(encodedAnimation);
    }

    void ICutsceneCommandHost.SetActorMovementAnimation(
        string actor,
        int angle,
        string encodedAnimation) =>
        RequireRalph(actor).SetScriptAnimation(encodedAnimation);

    void ICutsceneCommandHost.SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX) =>
        RequireRalph(actor).SetCollisionRadii(radiusY, radiusX);

    void ICutsceneCommandHost.MoveActorAtSpeed(string actor, int speed, int angle)
    {
        if (speed != 0x28)
        {
            throw new InvalidOperationException(
                $"Unsupported Ralph object speed ${speed:x2}; expected SPEED_100 ($28).");
        }
        RequireRalph(actor);
        _entity!.Move(speed, angle);
    }

    void ICutsceneCommandHost.SetActorZ(string actor, int zFixed) =>
        RequireRalph(actor).SetScriptDrawOffset(new Vector2(0, zFixed >> 8));

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible)
    {
        _flickering = true;
        RequireRalph(actor).SetScriptVisible(visible);
    }

    void ICutsceneCommandHost.WriteObjectByte(
        string actor,
        int address,
        int value)
    {
        RequireRalph(actor);
        if (address != 0x7f)
        {
            throw new InvalidOperationException(
                $"Ralph's command stream cannot write ${address:x2}=${value:x2}.");
        }
        _entity!.WriteByte(address, value);
    }

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        if (handler != "ralph_restoreMusic")
            throw new InvalidOperationException($"Unknown Ralph native script handler '{handler}'.");
        // scriptHelp.ralph_restoreMusic writes MUS_OVERWORLD to both active
        // music slots and restarts it before enableinput and scriptend.
        _context.Sound.SetNativeActiveMusic(SoundId.MusOverworld);
        _context.Sound.PlaySound(SoundId.MusOverworld);
    }

    void ICutsceneCommandHost.ScriptEnded()
    {
        _entity!.Delete();
        _initializationPending = false;
        _flickering = false;
    }

    private NpcCharacter RequireRalph(string actor)
    {
        if (actor != "Ralph" || _ralph is null)
            throw new InvalidOperationException($"Unknown Ralph command actor '{actor}'.");
        return _ralph;
    }

    private static Vector2I DirectionFromOriginalValue(int direction) => direction switch
    {
        0 => Vector2I.Up,
        1 => Vector2I.Right,
        2 => Vector2I.Down,
        3 => Vector2I.Left,
        _ => throw new InvalidOperationException(
            $"Unsupported wScreenTransitionDirection value ${direction:x2}.")
    };
}
