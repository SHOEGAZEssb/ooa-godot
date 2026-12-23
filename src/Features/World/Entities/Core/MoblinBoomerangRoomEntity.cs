
namespace Oracles;

internal sealed class MoblinBoomerangRoomEntity(MoblinBoomerangProjectile boomerang)
    : RoomEntityAdapter<MoblinBoomerangProjectile>(
        boomerang, boomerang.SetTransitionDrawOffset, NativeObjectPool.Part),
        IFixedRoomEntity, IPostObjectLinkContactRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.MoblinBoomerang) : null;
    public bool Finished => Entity.Finished;
    public bool UpdatesDuringDialogue => Entity.InitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => Entity.InitializationPending;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player, frame.Counter);
    // PART $21's imported mask admits Link and shields, not sword collisions.
    public void HandleLinkContact(Player player) => Entity.HandleLinkContact(player);
}
