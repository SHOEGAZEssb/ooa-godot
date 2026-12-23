
namespace Oracles;

internal sealed class BombRoomEntity(BombEffect bomb)
    : RoomEntityAdapter<BombEffect>(
        bomb, bomb.SetTransitionDrawOffset, NativeObjectPool.None),
        IFixedRoomEntity, IBombExplosionRoomEntity, IRoomEntityLifetime, IHeldObjectPositionRoomEntity,
        IScrollPersistentRoomEntity, INativeObjectGraphicsInitialization
{
    internal BombEffect Bomb => Entity;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.SetupPending
        ? ItemGraphicsHeaders.For(AssetRoot).Get(ItemId.Bomb) : null;
    public bool PersistsAcrossScroll => Entity.State == BombState.Held;
    public void EnterRoom(OracleRoomData room) => Entity.SetRoom(room.Group, room);
    public bool Finished => Entity.Finished;
    public bool CollisionEnabled => Entity.ExplosionCollisionEnabled;
    public Rect2 CollisionBounds => Entity.ExplosionBounds;
    public int CollisionZ => Entity.CollisionZ;
    public int CollisionZRadius => Entity.ExplosionRadius;
    public int Damage => Entity.Damage;

    public void UpdateHeldPosition(Player player) => Entity.UpdateHeldPosition(player);

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player, spawns);
}
