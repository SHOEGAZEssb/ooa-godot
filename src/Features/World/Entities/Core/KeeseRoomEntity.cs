
namespace Oracles;

internal sealed class KeeseRoomEntity
    : CombatEnemyRoomEntityAdapter<KeeseCharacter>, IFixedRoomEntity, ISomariaBlockCollisionRoomEntity,
        IBoomerangCollisionRoomEntity, INativeEnemyCounter2RoomEntity, IScreenTransitionPreloadRoomEntity,
        IPostObjectMeleeCollisionRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget, IGaleSeedTarget
{
    private readonly RoomEntityManager _owner;
    public bool MeleeReportsContact => true;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    {
        Entity.ClearSeedStun();
        BeginNativeGale(origin, random);
    }
    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns, _owner);
    bool IGaleSeedTarget.TryCatchGale(Rect2 bounds, int seedZ, Func<byte> random)
    {
        if (GaleCaught || Entity.NativeHitPending ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, seedZ, 7) ||
            WeaponCollisionEffect(ItemCollisionType.GaleSeed, bounds) != CollisionEffect.GaleSeed)
            return false;
        CatchStatusGale(bounds.GetCenter(), random);
        return true;
    }
    public int Counter2 { get => Entity.Counter2; set => Entity.Counter2 = value; }
    public KeeseRoomEntity(
        KeeseCharacter keese,
        EnemyCombatSourceDescriptor combatSource,
        RoomEntityManager owner, Action<int> soundRequested)
        : base(
            keese,
            keese.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                keese,
                keese.Record.DamageQuarters,
                keese.TakeDeferredSwordHit,
                keese.TakeSwordHit,
                keese.ApplySwordKnockback,
                soundRequested,
                deathPuffZHigh: () => keese.SpriteHeight),collisionZ:() => keese.SpriteHeight)
    { _owner = owner; }


    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeStateZero();
        return ScreenTransitionPresentation.Visible;
    }

    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.NativeHitPending, spawns);

    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player,Entity.Record.DamageQuarters);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player.Position, frame.Counter, frame.LinkTarget ?? frame.Player.EnemyContactPosition);
        if (Entity.IsDead && !Entity.HasCompletedKnockbackDeath && CombatDescriptor.Combat.CreateDeathPuff() is { } puff)
            spawns.Add(puff with { DecrementsRoomCount = CombatDescriptor.CountsAsEnemy });
    }

    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        if (effect != CollisionEffect.SwordLowKnockback || !Entity.TakeSwitchHookHit(linkPosition, hook.HitDamage)) return false;
        hook.NotifyObjectCollision();
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }
}
