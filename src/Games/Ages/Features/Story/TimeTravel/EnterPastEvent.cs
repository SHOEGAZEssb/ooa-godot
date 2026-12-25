
namespace Oracles;

/// <summary>Runs the one-shot first arrival in past room $1:$39.</summary>
internal sealed class EnterPastEvent :
    RoomCutsceneCommandHost, IRoomEntryEvent, ICutsceneCommandHost
{

    private const string VillagerActor = "Villager";
    private readonly RoomEventContext _context;
    private readonly EnterPastEventDatabase _database = new();
    private readonly EnterPastEventRecord _record;
    private CutsceneCommandRunner _runner;
    private NativeEventScriptNpcRoomEntity? _entity;
    private bool _initializationPending;
    private NpcCharacter? _villager;

    public EnterPastEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _runner = new CutsceneCommandRunner(this);
        if (_record.GlobalFlag != AgesGlobalFlag.EnterPastCutsceneDone)
        {
            throw new InvalidOperationException(
                $"Enter-past event uses global flag ${_record.GlobalFlag:x2}, expected $41.");
        }
    }

    public bool HasState => _initializationPending || _runner.Active;
    public bool BlocksGameplay => false;
    public bool RequiresRoomEventUpdate => false;
    internal bool Completed =>
        _context.Rooms.SaveData.HasGlobalFlag(_record.GlobalFlag);
    internal int Counter => _runner.Counter;
    internal int ZFixed => _runner.ZFixed;
    internal int CurrentCommandIndex => _runner.CurrentCommand?.Source.CommandIndex ?? -1;
    internal int CurrentCommandUpdates => _runner.CurrentCommandUpdates;
    internal EnterPastEventRecord Record => _record;

    public bool Matches(int group, OracleRoomData room) =>
        group == _record.Group && room.Id == _record.Room;

    public void Start()
    {
        ResetState();
        _villager = _context.RequireNpc(
            _record.Group,
            _record.Room,
            _record.InteractionId,
            _record.SubId,
            "INTERAC_MALE_VILLAGER");

        _initializationPending = true;
        _entity = new NativeEventScriptNpcRoomEntity(_villager, _context.Entities.RuntimeState, _context.Player,
            () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(_record.InteractionId, _record.SubId),
            InitializeActor, AdvanceActor);
        _context.Entities.ReplaceEventOwnedNpc(_villager, _entity);
    }

    void IRoomEntryEvent.Start(OracleRoomData _) => Start();

    public void UpdateFrame() { }

    private bool InitializeActor(NativeEventScriptNpcRoomEntity actor)
    {
        _initializationPending = false;
        // villager.s: state zero loads its graphics and @initSubid0d jumps
        // into @state1. The source script's flag branch deletes on that visit.
        if (Completed)
        {
            actor.Delete();
            return false;
        }
        actor.Npc.SetScriptAnimation(actor.Npc.Record.DownAnimation);
        actor.Npc.SetAnimationRate(0);
        actor.Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        _runner = new CutsceneCommandRunner(this, actor.Npc.NativeState);
        _runner.Start(_database.Commands);
        return true;
    }

    private void AdvanceActor(NativeEventScriptNpcRoomEntity actor)
    {
        if (_runner.Active) _runner.AdvanceFrame();
        if (actor.Finished) return;

        // interactionAnimateBasedOnSpeed samples the actual movement counter,
        // never the script's unrelated wait counter1.
        int animationUpdates = 1;
        if (actor.ReadByte(0x47) != 0 && actor.ReadByte(0x50) >= _record.AnimationDoubleSpeed)
            animationUpdates++;
        actor.Npc.AdvanceAnimationUpdates(animationUpdates);
        actor.Npc.PushPlayerAwayAndUpdateDrawPriority(_context.Player);
    }

    public void Cancel()
    {
        _villager = null;
        _entity = null;
        _initializationPending = false;
        ResetState();
        ReleaseInputControl();
    }

    public override RoomEventContext Context => _context;
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == "Villager";

    void ICutsceneCommandHost.SetDisabledObjects(int value)
    {
        if (value != 0x11)
        {
            throw new InvalidOperationException(
                $"villagerSubid0dScript requested unsupported wDisabledObjects ${value:x2}.");
        }
        base.SetDisabledObjects(value);
        RequireVillager(VillagerActor).SetAnimationRate(0.0f);
    }

    public override void ShowText(int textId, string message) =>
        _context.ShowDialogue(message, sourceTextId: textId);

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation) =>
        RequireVillager(actor).SetScriptAnimation(encodedAnimation);

    void ICutsceneCommandHost.SetActorMovementAnimation(
        string actor,
        int angle,
        string encodedAnimation) =>
        RequireVillager(actor).SetScriptAnimation(encodedAnimation);

    void ICutsceneCommandHost.SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX) =>
        RequireVillager(actor).SetCollisionRadii(radiusY, radiusX);

    void ICutsceneCommandHost.MoveActorAtSpeed(string actor, int speed, int angle)
    {
        RequireVillager(actor);
        _entity!.Move(speed, angle);
    }

    void ICutsceneCommandHost.SetActorZ(string actor, int zFixed)
    {
        RequireVillager(actor);
        _entity!.SetZFixed(zFixed);
    }

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        RequireVillager(actor).SetScriptVisible(visible);

    void ICutsceneCommandHost.ScriptEnded()
    {
        _entity!.Delete();
        _initializationPending = false;
    }

    private NpcCharacter RequireVillager(string actor)
    {
        if (actor != VillagerActor || _villager is null)
            throw new InvalidOperationException($"Unknown enter-past command actor '{actor}'.");
        return _villager;
    }

    private void ResetState()
    {
        _runner.Clear();
    }
}
