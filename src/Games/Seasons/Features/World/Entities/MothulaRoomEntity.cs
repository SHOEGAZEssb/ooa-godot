namespace Oracles;

internal sealed class MothulaRoomEntity(MothulaCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<MothulaCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, actor, EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id).DamageQuarters,
            actor.TakeDeferredSwordHit, actor.TakeBurnHit, actor.ApplySwordNoKnockback, world.OnSoundRequested, deathPuffAllowed: () => false,
            completedOutcome: () => RoomEnemyOutcome.BossTeardown(source.KillableEnemyIndex), acceptedHitSound: SoundId.SndBossDamage),
        collisionZ: () => actor.ZHigh), IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) Entity.UpdateFrame(default, spawns);
        return ScreenTransitionPresentation.Hidden;
    }
}
