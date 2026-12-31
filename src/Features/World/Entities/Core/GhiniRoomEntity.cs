
namespace Oracles;

internal sealed class GhiniRoomEntity : CombatEnemyRoomEntityAdapter<GhiniCharacter>,
    IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, INativeEnemyCounter1RoomEntity, IPostObjectLinkContactRoomEntity,
    IPostObjectMeleeCollisionRoomEntity, IPostObjectItemCollisionRoomEntity, IBoomerangCollisionRoomEntity,
    ISomariaBlockCollisionRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget, IGaleSeedTarget
{
    private TargetGhiniBehaviorProfile? _dataSourceCache;
    private TargetGhiniBehaviorProfile _data => _dataSourceCache ??= GhiniDatabase.For(AssetRoot).Target;
    private readonly Func<byte> _random;
    private readonly Func<bool> _freePart;
    protected override bool Stunned => Entity.StunCounter != 0;
    public bool MeleeReportsContact => true;
    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;
    internal GhiniRoomEntity(GhiniCharacter enemy, EnemyCombatSourceDescriptor source,
        Action<int> sound, Func<byte> random, Func<bool> freePart)
        : base(enemy, enemy.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(source,enemy,enemy.Record.DamageQuarters,
                enemy.TakeSwordHit,enemy.TakeBurnHit,enemy.ApplySwordKnockback,sound, deathPuffZHigh: () => enemy.ZFixed >> 8),
            collisionZ: () => enemy.ZFixed >> 8)
    { _random = random; _freePart = freePart; }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Counter,frame.LinkTarget ?? frame.Player.EnemyContactPosition);
        if (Entity.IsDead && !Entity.HasCompletedKnockbackDeath && CombatDescriptor.Combat.CreateDeathPuff() is { } puff)
            spawns.Add(puff with { DecrementsRoomCount = CombatDescriptor.CountsAsEnemy });
    }
    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player,Entity.Record.DamageQuarters);
    protected override void BeginSeedStatus(bool ember,int damage) => Entity.BeginSeedStatus(ember,damage);
    protected override bool SeedStatusAcceptsStrongKnockback => true;
    public bool ApplyItemCollision(RoomEntityItemCollision collision,Rect2 bounds,Vector2 origin,
        int damage,ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeItemCollision(collision,bounds,origin,damage,spawns,_data.ActiveCollisions,_data.Effects);
    protected override bool TryApplySwitchHookEffect(int effect,SwitchHookItem hook,Vector2 linkPosition)
    {
        if (effect != CollisionEffect.SwordLowKnockback || Entity.NativeHitPending || !Entity.TakeSwordHit(linkPosition,hook.HitDamage)) return false;
        Entity.ApplySwordKnockback(linkPosition,EnemyKnockbackStrength.Low); Entity.DeferNativeHitStatus();
        hook.NotifyObjectCollision(); CombatDescriptor.RequestSound(SoundId.SndDamageEnemy); return true;
    }
    public bool ApplySomariaBlockCollision(SomariaBlock block,ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block,Entity.Record.RawDamage,Entity.NativeHitPending,spawns);
    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds,Vector2 origin,SeedRecord seed,int collision,ICollection<RoomEntitySpawn> spawns)
    {
        if (!NativeCollisionEligible(collision,bounds,_data.ActiveCollisions,Entity.NativeHitPending)) return default;
        return ApplyStatusSeedCollision(_data.Effects[collision].Value,collision,bounds,origin,seed,spawns,_freePart,_random);
    }
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    public override void ReleaseBurn() => Entity.CompleteBurn();
    protected override void CatchStatusGale(Vector2 origin,Func<byte> random)
    { Entity.EnterGaleState(); BeginNativeGale(origin,random); }
    bool IGaleSeedTarget.TryCatchGale(Rect2 bounds,int seedZ,Func<byte> random)
    {
        if (!NativeCollisionEligible(ItemCollisionType.GaleSeed,bounds,_data.ActiveCollisions,Entity.NativeHitPending) ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ,seedZ,7)) return false;
        CatchStatusGale(bounds.GetCenter(),random); return true;
    }
}
