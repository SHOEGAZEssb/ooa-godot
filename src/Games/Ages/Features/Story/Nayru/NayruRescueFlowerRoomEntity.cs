
namespace Oracles;

internal sealed class NayruRescueFlowerRoomEntity : IRoomEntity,IFixedRoomEntity,IUpdatesDuringDialogueRoomEntity,IUpdatesDuringRoomEntityFreeze
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly MakuTreeAdviceDatabase _data;
    private readonly NayruRescueActorRoomEntity _parent;
    private readonly NpcCharacter _actor;
    public Node2D Node => _actor;
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    internal NayruRescueFlowerRoomEntity(MakuTreeAdviceDatabase data,NayruRescueActorRoomEntity parent)
    {_data=data;_parent=parent;_actor=NpcCharacter.CreateFromRecord(data.Flower, AgesGameContent.AssetRoot);_actor.SetBlocksLink(false);_actor.SetAnimationRate(0);}
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {_actor.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);_actor.SetScriptAnimation(_parent.FlowerFrowning?_data.FrowningFlower:_parent.SubId==4?_data.CreditsFlower:_data.Flower.UpAnimation);}
    public void SetTransitionDrawOffset(Vector2 offset) => _actor.SetTransitionDrawOffset(offset);
}
