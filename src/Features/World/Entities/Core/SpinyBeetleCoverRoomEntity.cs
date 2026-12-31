
namespace Oracles;

internal sealed class SpinyBeetleCoverRoomEntity : CombatEnemyRoomEntityAdapter<SpinyBeetleCoverCharacter>,
    IFixedRoomEntity, INativeBraceletRoomEntity, IItemCollisionHittableRoomEntity, IScrollPersistentRoomEntity,
    IScreenTransitionPreloadRoomEntity,
    ISeedCollisionTarget, IBurningEnemyTarget, IPostObjectMeleeCollisionRoomEntity,
    IPostObjectItemCollisionRoomEntity, IBoomerangCollisionRoomEntity, ISomariaBlockCollisionRoomEntity
{
    private Action<INativeBraceletRoomEntity>? _publishGrabbable;
    private readonly Func<bool> _freePart;
    private readonly EnemySlotPool _slots;
    private readonly Action _clearScrollRetention;
    public bool MeleeReportsContact => !Entity.RockCollision;
    public bool PersistsAcrossScroll => _slots.ReadPublishedEnabled(this) is byte enabled &&
        NativeObjectEnabledState.IsRetained(enabled);
    public void EnterRoom(OracleRoomData room) => Entity.EnterRoom(room);
    public override bool FreezesDuringSeedBurn => false;
    public override int DimitriCollisionType => EnemyId.BushOrRock;
    public override int DimitriCollisionMode => Entity.Settings.Mode;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        PrepareForScreenTransition(null, spawns);

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState(player);
        return ScreenTransitionPresentation.Visible;
    }

    internal SpinyBeetleCoverRoomEntity(SpinyBeetleCoverCharacter actor, Action<int> sound, Func<bool> freePart, EnemySlotPool slots)
        : base(actor, actor.SetTransitionDrawOffset, EnemyCombatDescriptor.Special(
            new EnemyCombatComponent(() => actor.IsDead, () => actor.CollisionBounds,
                actor.BreakCover, damage => actor.BreakCover(actor.Position, damage), _ => { }, () => null,
                (_, _) => { }), false, 0,
            completedOutcome: () => RoomEnemyOutcome.SilentDeletion(decrementsRoomCount: false),
            soundRequested: sound,
            source: new EnemyCombatSourceDescriptor(actor.AssetRoot, EnemyId.BushOrRock, actor.Settings.SubId,
                actor.Settings.Mode, EnemyCombatSourceDescriptor.Uncounted, 0,
                "object_code/common/enemies/bushOrRock.s:enemyCode58")),
            collisionZ: () => actor.ZHigh)
    {
        _freePart = freePart;
        _slots = slots;
        _clearScrollRetention = () => SetScrollRetention(false);
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        bool wasGrabbable = Entity.Grabbable;
        Entity.UpdateFrame(frame.Player, frame.Counter, spawns, _clearScrollRetention);
        if (wasGrabbable && Entity.Grabbable) _publishGrabbable?.Invoke(this);
    }
    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish) => _publishGrabbable = publish;
    public void UpdateHeldPosition(Player player) => Entity.UpdateHeldPosition(player);
    public bool TryUseBracelet(Player player, Vector2I direction)
    {
        bool held = Entity.Held;
        if (!Entity.UseBracelet(player, direction)) return false;
        // makeLinkPickupObjectH sets enabled bit 1 on the accepted pickup;
        // release leaves it set until the child's own thrown visit.
        if (!held && Entity.Held) SetScrollRetention(true);
        return true;
    }

    private void SetScrollRetention(bool retained)
    {
        if (_slots.ReadPublishedEnabled(this) is not byte enabled)
            throw new InvalidOperationException("ENEMY $58 must own its native allocation before changing scroll retention.");
        byte next = (byte)(retained ? enabled | 2 : enabled & ~2);
        if (next != enabled) _slots.PublishNativeEnabled(_slots.IndexOf(this), next);
    }
    public override bool ApplySwordHit(Rect2 bounds,Vector2 origin,int damage,EnemyKnockbackStrength strength,ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.RockCollision) return !GaleCaught && !Entity.NativeHitPending &&
            WeaponCollisionEffect(ItemCollisionType.L1Sword, bounds) is not null;
        return base.ApplySwordHit(bounds,origin,damage,strength,spawns);
    }
    public bool ApplySomariaBlockCollision(SomariaBlock block,ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block,Entity.RawDamage,Entity.NativeHitPending,spawns);
    public int BurnTargetId => DimitriCollisionType;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    public override void ReleaseBurn() => Entity.ReleaseBurn();
    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds,Vector2 origin,SeedRecord seed,int collision,ICollection<RoomEntitySpawn> spawns)
    {
        if (GaleCaught || Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect)
            return default;
        switch(effect)
        {
            case CollisionEffect.None: return new(true,SeedHitResult.None,false);
            case CollisionEffect.Effect20: break;
            case CollisionEffect.Burn:
                Entity.BeginBurn(-unchecked((sbyte)seed.Damage));
                if (_freePart()) spawns.Add(new BurningEnemySpawn(this));
                break;
            case CollisionEffect.SwordNoKnockback: Entity.BreakCover(origin,-unchecked((sbyte)seed.Damage)); break;
            default: throw new NotSupportedException($"bushOrRock.s: ENEMY$58:${Entity.Settings.SubId:x2} seed effect${effect:x2}.");
        }
        return new(true,seed.SeedItem==ItemId.MysterySeed?SeedHitResult.ActivateRandomSeed:SeedHitResult.Activate,effect==CollisionEffect.Effect20);
    }
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 bounds, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled || !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, bounds)) return false;
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int column = ItemColumn(collision);
        if (!data.EnemyEnabled(DimitriCollisionType, column)) return false;
        int effect = data.Effect(DimitriCollisionMode, column);
        if (effect is CollisionEffect.None or CollisionEffect.Effect20 or CollisionEffect.Effect1c) return true;
        return Entity.BreakCover(origin, damage);
    }
}
