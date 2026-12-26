
namespace Oracles;

internal sealed class SwoopBossRoomEntity
    : CombatEnemyRoomEntityAdapter<SwoopBoss>, IFixedRoomEntity,
        IPlayerRestriction, IScreenTransitionPreloadRoomEntity
{
    protected override int GaleCollisionMode => ObjectCollisionDatabase.For(AgesGameContent.AssetRoot).EnemyMode(Entity.Record.Id);

    internal SwoopBossRoomEntity(SwoopBoss boss)
        : base(
            boss,
            boss.SetTransitionDrawOffset,
            EnemyCombatDescriptor.Special(
                EnemyCombatComponent.WithContactDamage(
                    () => boss.IsDead,
                    () => boss.CollisionBounds,
                    boss.TakeSwordHit,
                    boss.TakeBurnHit,
                    boss.OverlapsLinkAtCollisionHeight,
                    () => boss.Position,
                    boss.Record.DamageQuarters,
                    () => null),
                countsAsEnemy: true,
                killableEnemyIndex: 0,
                completedOutcome: () =>
                    RoomEnemyOutcome.BossTeardown(
                        killableEnemyIndex: 0)),
            collisionZ: () => boss.ZFixed >> 8)
    {
    }

    // enemyBoss_beginMiniboss clears wDisabledObjects and wMenuDisabled
    // as soon as the introductory text closes, before the first wing flap.
    public bool DisablesSword => Entity.IntroControlsLocked;
    public bool DisablesItems => DisablesSword;
    public bool DisablesMovement => DisablesSword;
    public bool DisablesMenus => DisablesSword;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player, spawns);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition(spawns);
        return ScreenTransitionPresentation.Hidden;
    }

}
