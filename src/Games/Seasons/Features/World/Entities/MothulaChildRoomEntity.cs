namespace Oracles;

internal sealed class MothulaChildRoomEntity(MothulaChildCharacter actor, RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<MothulaChildCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(new(world.AssetRoot, SeasonsEnemyId.MothulaChild, actor.NativeSubid,
            ObjectCollisionDatabase.For(world.AssetRoot).EnemyMode(SeasonsEnemyId.MothulaChild),
            EnemyCombatSourceDescriptor.Uncounted, 0, "mothulaChild.s:enemyCode47"), actor,
            EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.MothulaChild).DamageQuarters,
            actor.TakeDeferredSwordHit, actor.TakeBurnHit, actor.ApplySwordKnockback, world.OnSoundRequested)),
    IFixedRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
}
