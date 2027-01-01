namespace Oracles;

// a credits script actor owns one physical interaction's interpreter and
// logical position together. Source handlers still own their distinct state
// machines and decide which script operations are valid.
internal abstract class CreditsScriptActorRoomEntity : RoomCutsceneCommandHost, IRoomEntity, IFixedRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    protected readonly BlackTowerEndingDatabase _data;
    protected readonly NpcCharacter _actor;
    protected readonly CutsceneCommandRunner _runner;
    protected Vector2 _position;

    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public override RoomEventContext Context { get; }
    internal int State { get; private protected set; }
    internal NpcCharacter Actor => _actor;
    internal Vector2 PrecisePosition => _position;
    public Node2D Node => _actor;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    protected int Signal => Context.Entities.RuntimeState.ReadWramByte(0xcfc0);

    protected CreditsScriptActorRoomEntity(RoomEventContext context, BlackTowerEndingDatabase data,
        int id, int subid, Vector2 position)
    {
        Context = context;
        _data = data;
        _position = position;
        _actor = data.Actor(id, subid, position);
        _runner = new(this);
    }

    public abstract void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns);
    public void SetTransitionDrawOffset(Vector2 offset) => _actor.SetTransitionDrawOffset(offset);
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Actor";
    public override void MoveActorAtSpeed(string actor, int speed, int angle) =>
        _actor.Position = NativeObjectMovement.ApplySpeed(Context.Entities.RuntimeState, ref _position, speed, angle);
}
