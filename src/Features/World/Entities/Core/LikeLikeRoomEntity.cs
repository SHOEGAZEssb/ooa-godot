
namespace Oracles;

internal sealed class LikeLikeRoomEntity : CombatEnemyRoomEntityAdapter<LikeLikeCharacter>,
    IFixedRoomEntity, IPostObjectLinkContactRoomEntity, IScreenTransitionPreloadRoomEntity,
    IPostObjectItemCollisionRoomEntity, IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, ISomariaBlockCollisionRoomEntity, IBoomerangCollisionRoomEntity
{
    protected override bool BoomerangHitPending => Entity.PendingHit;
    private readonly Func<bool> _freePart;
    private readonly Func<byte> _random;
    private readonly Action _shieldLost;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool UpdatesDuringDialogue => Entity.State == 0;
    public bool MeleeReportsContact => true;
    public bool UpdatesDuringRoomEntityFreeze => Entity.State == 0;
    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.PendingHit, spawns, deferNativeStatus: false);

    internal LikeLikeRoomEntity(LikeLikeCharacter enemy, EnemyCombatSourceDescriptor source, Action<int> sound,
        Func<bool> freePart, Func<byte> random, Action shieldLost)
        : base(enemy, enemy.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(source, enemy, 0, enemy.TakeSwordHit, _ => false,
                enemy.ApplySwordKnockback, sound), collisionZ: () => enemy.ZFixed >> 8)
    { _freePart = freePart; _random = random; _shieldLost = shieldLost; }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player, frame.AnyButtonJustPressed, frame.Counter, _shieldLost);
        if (Entity.IsDead && !Entity.DiedInHazard)
            QueueCountedDeathPuff(spawns);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { Entity.InitializeState(); return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden; }

    public override void HandleLinkContact(Player player)
    {
        if (GaleCaught || !Entity.CollisionEnabled || Entity.PendingHit || Entity.StunCounter != 0 ||
            Entity.KnockbackCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, player.EnemyContactZ, 7) ||
            !Player.EnemyCollisionOverlaps(player.EnemyContactPosition, Entity.CollisionBounds)) return;
        // $24's active mask excludes all shields. Effect$3a/$3d only publishes
        // status; the next enemy update performs the surrounded-wall test.
        if (player.RequestLikeLikeGrab(Entity.Position, NativeItemReactionFlags)) Entity.MarkCapture();
    }

    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if(!base.TryTakeEnemyOutcome(out outcome))return false;
        Entity.NotifyDeletion();
        return true;
    }

    public void SetLinkSwordState(SwordActionState state, int level,int? itemCollisionType=null) =>
        _swordCollision = itemCollisionType??SwordCollision.Type(state, level);
    public override bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns) =>
        Hit(_swordCollision, hitbox, sourcePosition, damage, spawns);
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox, Vector2 sourcePosition,
        int damage, ICollection<RoomEntitySpawn> spawns) => Hit(ItemColumn(collision), hitbox, sourcePosition, damage, spawns);
    private bool Hit(int collision, Rect2 bounds, Vector2 origin, int damage, ICollection<RoomEntitySpawn> spawns)
    {
        var data = Entity.Behavior;
        if (!NativeCollisionEligible(collision, bounds, data.ActiveCollisions, Entity.PendingHit)) return false;
        int effect = data.CollisionEffects[collision].Value;
        if (effect == CollisionEffect.None) return false;
        if (effect == CollisionEffect.Bump) return base.ApplyMeleeItemCollision(collision, bounds, origin, damage, spawns);
        var strength = CollisionKnockback(collision, effect);
        return base.ApplySwordHit(bounds, origin, damage, strength, spawns);
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns)
    {
        var data = Entity.Behavior;
        if (!NativeCollisionEligible(collisionType, bounds, data.ActiveCollisions, Entity.PendingHit)) return default;
        return ApplyStatusSeedCollision(data.CollisionEffects[collisionType].Value, collisionType,
            bounds, origin, seed, spawns, _freePart, _random);
    }
    protected override void BeginSeedStatus(bool ember, int damage)
    {
        if (ember) Entity.BeginEmberHit();
        else Entity.BeginPegasusHit();
    }
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    { Entity.ClearSeedStun(); BeginNativeGale(origin, random); }
    protected override bool SeedStatusDisablesCollision(int effect) => effect != CollisionEffect.SwordLowKnockback;
    public int BurnTargetId => 0x24;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
}
