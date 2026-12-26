
namespace Oracles;

internal sealed class ShadowHagBugRoomEntity
    : CombatEnemyRoomEntityAdapter<ShadowHagBug>, IFixedRoomEntity,
      IPostObjectMeleeCollisionRoomEntity, IPostObjectLinkContactRoomEntity
{
    public bool MeleeReportsContact => true;

    internal ShadowHagBugRoomEntity(ShadowHagBug bug, Action<int> soundRequested)
        : base(bug, bug.SetTransitionDrawOffset, EnemyCombatDescriptor.WithContactDamage(
            new(bug.AssetRoot, bug.Record.Id, 1, ObjectCollisionDatabase.For(bug.AssetRoot).EnemyMode(bug.Record.Id),
                EnemyCombatSourceDescriptor.Uncounted, 0, "shadowHag.s:ecom_spawnUncountedEnemyWithSubid01"),
            bug, bug.Record.DamageQuarters, bug.TakeSwordHit, bug.TakeBurnHit,
            (_, _) => { }, soundRequested, deathPuffPosition: () => bug.Position.Floor(),
            deathPuffAllowed: () => bug.DeathPuff,
            completedOutcome: () => bug.DeathPuff ? RoomEnemyOutcome.EnemyDieUncounted()
                : RoomEnemyOutcome.SilentDeletion(decrementsRoomCount: false),
            deathPuffZHigh: () => bug.ZFixed >> 8), collisionZ: () => bug.ZFixed >> 8)
    { }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.LinkTarget ?? frame.Player.EnemyContactPosition, spawns);
}

internal sealed record ShadowHagBugSpawn(
    ShadowHagBoss Owner,
    Vector2 Position) : RoomEntitySpawn(UpdateThisFrame: true);
