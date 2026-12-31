
namespace Oracles;

internal sealed class GiantGhiniChildRoomEntity
    : CombatEnemyRoomEntityAdapter<GiantGhiniChild>, IFixedRoomEntity,
        IPlayerRestriction, IAfterPlayerUpdateRoomEntity, IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    protected override int GaleCollisionMode => ObjectCollisionDatabase.For(AgesGameContent.AssetRoot).EnemyMode(Entity.Record.Id);
    public GiantGhiniChildRoomEntity(
        GiantGhiniChild child,
        Action<int> soundRequested)
        : base(
            child, child.SetTransitionDrawOffset,
            EnemyCombatDescriptor.Special(
                new EnemyCombatComponent(
                    () => child.IsDead,
                    () => child.CollisionBounds,
                    child.TakeDeferredSwordHit,
                    child.TakeBurnHit,
                    child.HandleLinkContact,
                    () => child.IsDead
                        ? new EnemyDeathPuffSpawn(
                            child.Position,
                            EnemyId: child.Record.Id, ZHigh: child.ZHigh, SourceEnemy: child)
                        : null,
                    (sourcePosition, strength) =>
                    {
                        child.ApplySwordKnockback(sourcePosition, strength);
                        soundRequested(SoundId.SndDamageEnemy);
                    }),
                countsAsEnemy: true,
                killableEnemyIndex: 0,
                completedOutcome: () =>
                    child.State == ChildState.Fading
                        ? RoomEnemyOutcome.SilentDeletion(
                            decrementsRoomCount: true)
                        : RoomEnemyOutcome.EnemyDie(
                            killableEnemyIndex: 0),
                soundRequested: soundRequested,
                source: new(child.AssetRoot, child.Record.Id, child.NativeSubId,
                    ObjectCollisionDatabase.For(child.AssetRoot).EnemyMode(child.Record.Id), 0, 0,
                    "giantGhini.s:spawnChildren")), collisionZ: () => child.ZHigh)
    { }

    public bool MeleeReportsContact => true;
    public bool DisablesSword => Entity.DisablesItems;
    public bool AlternatesMovementWithSwordRestriction => false;
    public bool DisablesItems => Entity.DisablesItems;
    public bool DisablesMovement => Entity.SlowsLink;
    public void AfterPlayerUpdate() => Entity.ClearRestrictions();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition(spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(
            frame.Player, frame.AnyButtonJustPressed, frame.Counter, spawns);
}
