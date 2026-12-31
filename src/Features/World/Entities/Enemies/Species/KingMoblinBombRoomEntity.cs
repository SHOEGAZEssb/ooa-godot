
namespace Oracles;

internal sealed class KingMoblinBombRoomEntity(KingMoblinBomb actor)
    : RoomEntityAdapter<KingMoblinBomb>(actor,actor.SetTransitionDrawOffset, NativeObjectPool.Part), IFixedRoomEntity, IRoomEntityLifetime, IBraceletInteractableRoomEntity, IBraceletChildRoomEntity, IPostObjectLinkContactRoomEntity, INativePartSlotRoomEntity
{
    public void BindPartSlot(int slot)
    {
        if (Entity.Minion is null) Entity.Boss.BindNativeBombAddress(slot);
    }
    public NativeBraceletThrow? NativeThrow => Entity.ReservedThrow;
    public bool ReservedBraceletChildActive => Entity.ReservedBraceletChildActive;
    public void WriteReservedBraceletAngle(int angle) => Entity.WriteReservedBraceletAngle(angle);
    public bool Finished => Entity.IsDead;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame);
    public bool TryUseBracelet(Player player,Vector2I direction) => Entity.TryUseBracelet(player,direction);
    public void UpdateBraceletChild(Player player, bool frozen = false) => Entity.UpdateBraceletChild(player, frozen);
    public void HandleLinkContact(Player player) => Entity.HandleLinkContact(player);
}
