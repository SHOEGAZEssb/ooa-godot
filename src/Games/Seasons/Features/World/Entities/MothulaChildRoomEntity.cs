namespace Oracles;

internal sealed class MothulaChildRoomEntity(MothulaChildCharacter actor, RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<MothulaChildCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(new(world.AssetRoot, SeasonsEnemyId.MothulaChild, 0,
            ObjectCollisionDatabase.For(world.AssetRoot).EnemyMode(SeasonsEnemyId.MothulaChild),
            EnemyCombatSourceDescriptor.Uncounted, 0, "mothulaChild.s:enemyCode47"), actor,
            EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.MothulaChild).DamageQuarters,
            actor.TakeSwordHit, actor.TakeBurnHit, actor.ApplySwordKnockback, world.OnSoundRequested)),
    IFixedRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
}
