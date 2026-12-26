
namespace Oracles;

// INTERAC $21:$18 has no enabled-bit guard and deletes in its first dispatch.
internal sealed partial class DungeonCrystalRestoreRoomEntity(DungeonObjectRecord record,
    SharedInteractionDatabase database, OracleSaveData save, OracleRuntimeState runtime) : Node2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public override void _Ready() => Hide(); // logic-only INTERAC $21:$18 has no sprite.
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Dispatch();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { Dispatch(); return ScreenTransitionPresentation.Hidden; }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    private void Dispatch()
    {
        Hide(); // keep first-visit deletion hidden during incoming screen preloading too.
        if (Finished) return;
        int value = runtime.ReadField("wSwitchState");
        foreach (var flag in database.CrystalFlags)
            if (save.HasRoomFlag(record.Group, flag.Room, flag.Flag)) value |= 1 << flag.Bit;
        runtime.SetField("wSwitchState", (byte)value);
        Finished = true;
    }
}
