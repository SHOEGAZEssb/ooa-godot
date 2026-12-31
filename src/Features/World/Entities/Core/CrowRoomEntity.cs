
namespace Oracles;

internal sealed class CrowRoomEntity
    : CombatEnemyRoomEntityAdapter<CrowCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;
    private readonly RoomEntityManager _owner;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);

    public CrowRoomEntity(
        CrowCharacter crow,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested,
        RoomEntityManager owner)
        : base(
            crow,
            crow.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                crow,
                crow.Record.DamageQuarters,
                (_, damage) => crow.TakeSwordHit(damage),
                damage => crow.TakeSwordHit(damage),
                crow.ApplySwordKnockback,
                soundRequested,
                // enemyCreateDeathPuff copies unprojected high XYZ.
                deathPuffZHigh: () => crow.Z,
                deathPuffAllowed: () => !crow.DeletedOutOfBounds,
                completedOutcome: () => crow.DeletedOutOfBounds
                    ? RoomEnemyOutcome.SilentDeletion(
                        decrementsRoomCount: false)
                    : RoomEnemyOutcome.EnemyDie(
                        combatSource.KillableEnemyIndex)),
            collisionZ: () => crow.Z)
    { _owner = owner; }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns,
            _owner);

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    {
        Entity.ClearSeedStun();
        BeginNativeGale(origin, random);
    }

    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    public override void ReleaseBurn() => Entity.ReleaseBurn();
    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.LinkTarget ?? frame.Player.EnemyContactPosition, frame.Counter);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

}
