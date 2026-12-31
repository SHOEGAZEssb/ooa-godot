
namespace Oracles;

internal sealed class BabyCuccoRoomEntity(BabyCuccoCharacter cucco, EnemySlotPool slots)
    : RoomEntityAdapter<BabyCuccoCharacter>(
        cucco, cucco.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, INativeBraceletRoomEntity,
        IRoomEntityLifetime, IRoomEnemyCounterEntity, IScrollPersistentRoomEntity, INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    private Action<INativeBraceletRoomEntity>? _publish;
    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish) => _publish = publish;
    public void UpdateHeldPosition(Player player) => Entity.UpdateHeldPosition(player);
    public bool PersistsAcrossScroll => slots.ReadPublishedEnabled(this) is byte enabled &&
        NativeObjectEnabledState.IsRetained(enabled);
    public void EnterRoom(OracleRoomData room) => Entity.EnterRoom(room);
    public bool Finished => Entity.IsDead;
    public bool CountsAsEnemy => !Finished;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(AssetRoot).GraphicsHeader(EnemyId.BabyCucco) : null;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeStateZero();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.State == BabyCuccoState.Following && !Finished) _publish?.Invoke(this);
        Entity.UpdateFrame(frame.Player, spawns);
    }

    public bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        bool held = Entity.State == BabyCuccoState.Held;
        if (!Entity.TryUseBracelet(player, releaseDirection)) return false;
        if (!held && Entity.State == BabyCuccoState.Held && slots.ReadPublishedEnabled(this) is byte enabled)
            slots.PublishNativeEnabled(slots.IndexOf(this), (byte)(enabled | 2));
        return true;
    }
}
