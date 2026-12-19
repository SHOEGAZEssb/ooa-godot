namespace Oracles;

// $27 has an empty active collision mask. Only its own reflected PART can hit it.
internal sealed class DekuScrubEnemyRoomEntity(DekuScrubEnemy enemy, int flags)
    : RoomEntityAdapter<DekuScrubEnemy>(enemy, enemy.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IPlayerInteractable, IRoomEnemyCounterEntity,
        IBombchuTargetRoomEntity, INativeEnemyCounter1RoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;
    public BombchuTarget BombchuTarget => new(Entity.Record.Id, Entity.Visible, Entity.Position, Entity.CollisionBounds, Entity.Health);
    public bool CountsAsEnemy => (flags & EnemyCombatSourceDescriptor.Uncounted) == 0;
    public bool UpdatesDuringDialogue => Entity.InitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => Entity.InitializationPending;
    public bool TryInteract(Player player) => Entity.TryInteract(player);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return ScreenTransitionPresentation.Hidden;
    }
}
