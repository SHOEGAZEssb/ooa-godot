namespace Oracles;

// INTERAC_MAKU_TREE uses the physical slot for initialization and script dispatch.
internal sealed class MakuTreeRoomEntity(NpcCharacter tree, RoomEventContext context,
    MakuTreeCutsceneRecord data, MakuTreeDisappearanceEvent owner)
    : NativeNpcRoomEntity(tree, context.Entities.RuntimeState, context.Player,
        index => index switch { 0 => data.Animation0, 1 => data.Animation1, 2 => data.Animation2,
            3 => data.Animation3, 4 => data.Animation4, _ => throw new ArgumentOutOfRangeException(nameof(index)) },
        _ => string.Empty)
{
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        owner.InitializeTreeSlot(this);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        owner.AdvanceTreeSlot();
        return true;
    }
}
