
namespace Oracles;

internal sealed class ItemDropRoomEntity(
    ItemDropEffect drop,
    Action<Vector2, HazardType> enteredHazard,
    bool allocatedByGetFreePartSlot = false)
    : RoomEntityAdapter<ItemDropEffect>(drop, drop.SetTransitionDrawOffset, NativeObjectPool.Part),
        IFixedRoomEntity, IRoomEntityLifetime,
        ILinkSwordCollectibleRoomEntity, IPostObjectMeleeCollisionRoomEntity,
        INativePartHealthRoomEntity, IBoomerangCollisionRoomEntity,
        IAttachableCollectibleRoomEntity, IUpdatesDuringDialogueRoomEntity,
        IUpdatesDuringRoomEntityFreeze, INativePartSlotRoomEntity, IMinecartCollisionRoomEntity, INativeObjectGraphicsInitialization
{
    internal bool AllocatedByGetFreePartSlot => allocatedByGetFreePartSlot;
    public bool GraphicsOnlyOnRoomArrival => false;
    public bool MeleeReportsContact => false; // collisionEffect23 only clears Part.health.
    public byte? PendingGraphicsHeader => Entity.State == DropState.Initializing
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.ItemDrop) : null;
    public void BindPartSlot(int slot) => Entity.SetPartSlot(slot);
    public bool UpdatesDuringDialogue => Entity.State == DropState.Initializing;
    public bool UpdatesDuringRoomEntityFreeze => Entity.State == DropState.Initializing;
    public void AttachToItem(Func<ItemDropCarrier?> carrier, int? nativePage = null) => Entity.AttachToItem(carrier, nativePage);
    public BoomerangCollisionResponse ApplyBoomerangCollision(BoomerangItem item, ICollection<RoomEntitySpawn> spawns)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        if (!data.PartEnabled(PartId.ItemDrop, item.CollisionType) || !item.CollisionEnabled || !Entity.CanAttachToItem ||
            !RoomEntityManager.ObjectCollisionZOverlaps(Entity.ZFixed >> 8, item.ZHigh, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, item.CollisionBounds)) return default;
        if (data.Effect(EnemyCollisionMode.Item, item.CollisionType) != 0x24)
            throw new InvalidOperationException("PART_ITEM_DROP mode$01 column$17 must select collisionEffect24.");
        return new(true, true);
    }
    public bool ApplyMinecartCollision(MinecartCollisionRoomEntity item, ICollection<RoomEntitySpawn> spawns)
    {
        const int collectPartEffect = 0x23;
        var data = ObjectCollisionDatabase.For(AssetRoot);
        if (!item.CollisionEnabled || !data.PartEnabled(PartId.ItemDrop, item.CollisionType)) return false;
        if (data.Effect(EnemyCollisionMode.Item, item.CollisionType) != collectPartEffect)
            throw new InvalidOperationException("PART_ITEM_DROP and ITEM_MINECART_COLLISION must select collisionEffect23.");
        return Entity.TryCollectWithCartWeapon(item.Bounds, item.Z);
    }

    public void ClearHealthAndCollision() => Entity.ClearHealthAndCollision();
    public bool Finished => Entity.Finished;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player, frame.Counter);
        HazardType pending = Entity.TakePendingHazardEffect();
        if (pending != HazardType.None)
            enteredHazard(Entity.Position, pending);
    }

    public void OnFinished(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.FinishedHazard is
            HazardType.Water or HazardType.Lava)
        {
            enteredHazard(Entity.Position, Entity.FinishedHazard);
        }
        else if (Entity.FinishedHazard == HazardType.Hole)
        {
            spawns.Add(new FallingDownHoleSpawn(Entity.Position));
        }
    }

    public bool TryCollectWithSword(Rect2 hitbox) =>
        Entity.TryCollectWithSword(hitbox);
}
