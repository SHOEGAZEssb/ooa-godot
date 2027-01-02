namespace Oracles;

internal sealed class FacadeRoomEntity(FacadeCharacter actor, EnemyCombatSourceDescriptor source, Action<int> sound)
    : CombatEnemyRoomEntityAdapter<FacadeCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, actor, 0, actor.TakeSwordHit, actor.TakeBurnHit,
            (_, _) => { }, sound, deathPuffAllowed: () => !actor.IsMiniboss,
            completedOutcome: () => actor.IsMiniboss ? RoomEnemyOutcome.BossTeardown(source.KillableEnemyIndex) : RoomEnemyOutcome.EnemyDie(source.KillableEnemyIndex))),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("facade.s state zero requires the room's Link owner.");
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null) throw new InvalidOperationException("facade.s state zero requires the room's Link owner.");
        if (Entity.InitializationPending) Entity.UpdateFrame(new(player, 0, false), spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
