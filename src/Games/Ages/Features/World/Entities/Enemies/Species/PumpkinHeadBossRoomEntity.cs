
namespace Oracles;

internal sealed class PumpkinHeadBossRoomEntity : INativeEnemyRoomEntity, IFixedRoomEntity,
    ILinkContactEntity, ISwordHittableRoomEntity, ISeedHittableRoomEntity,
    IRoomEntityLifetime, IRoomEnemyCounterEntity, IRoomEnemyOutcomeSource,
    IObjectCollisionHeightRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
    INativeObjectGraphicsInitialization, ITasEnemySlotIdentity, IPostObjectMeleeCollisionRoomEntity,
    ILinkSwordStateAwareRoomEntity
{
    private readonly PumpkinHeadBoss _boss;
    private readonly int _damage;
    private readonly EnemyCombatSourceDescriptor _source;
    private bool _outcomeTaken;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }
    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _swordCollision = itemCollisionType ?? SwordCollision.Type(state, level);
    internal PumpkinHeadBossRoomEntity(
        PumpkinHeadBoss boss,
        int damage, EnemyCombatSourceDescriptor source)
    {
        _boss = boss;
        _damage = damage;
        _source = source;
    }

    public Node2D Node => _boss;
    public bool Finished => _boss.IsDead;
    public bool CountsAsEnemy => !_boss.IsDead;
    public bool UpdatesDuringDialogue => _boss.InitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => _boss.InitializationPending;
    EnemyCombatSourceDescriptor? ITasEnemySlotIdentity.Source => _source;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _boss.InitializationPending
        ? EnemyDefinitionDatabase.For(_source.AssetRoot).GraphicsHeader(_source.Id) : null;
    public int CollisionZ => _boss.CollisionZ;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _boss.UpdateFrame(frame.Player, spawns, frame.Counter, frame.LinkTarget ?? frame.Player.EnemyContactPosition);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        _boss.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Hidden;
    }
    public void HandleLinkContact(Player player) => _boss.HandleLinkContact(player, _damage);
    public bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = false;
        if (!_boss.BodyTargetActive || !RoomEntityManager.ObjectCollisionXYOverlaps(_boss.CollisionBounds, hitbox)) return false;
        var collision = ObjectCollisionDatabase.For(_source.AssetRoot);
        if (!collision.EnemyEnabled(_source.Id, _swordCollision)) return false;
        int effect = collision.Effect(_source.CollisionMode, _swordCollision);
        if (effect == CollisionEffect.None) return true;
        if (effect == CollisionEffect.Effect1c) { _boss.PublishBodyDeflection(); return MeleeReportsContact = true; }
        if (effect != CollisionEffect.Effect21) throw new NotSupportedException($"Pumpkin body ENEMY $78 collision effect ${effect:x2}.");
        return MeleeReportsContact = _boss.ApplyBodySwordHit(hitbox, damage);
    }
    public SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns) =>
        seedItem == ItemId.MysterySeed && _boss.CollisionBounds.Intersects(hitbox)
            ? SeedHitResult.Activate
            :
        seedItem == ItemId.EmberSeed &&
        _boss.ApplySwordHit(hitbox, sourcePosition, 2, spawns)
            ? SeedHitResult.Consume
            : seedItem == ItemId.ScentSeed &&
                _boss.ApplySwordHit(hitbox, sourcePosition, 2, spawns)
                ? SeedHitResult.Activate
            : SeedHitResult.None;

    public bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!Finished || _outcomeTaken)
        {
            outcome = default;
            return false;
        }

        _outcomeTaken = true;
        outcome = RoomEnemyOutcome.BossTeardown(killableEnemyIndex: 0);
        return true;
    }

    public void SetTransitionDrawOffset(Vector2 offset) =>
        _boss.SetTransitionDrawOffset(offset);
}

// Each follower owns its ENEMY slot and state-zero admission. The encounter
// shares presentation and combat data with the body; shadow allocation never
// gates these two original handler visits.
internal sealed class PumpkinHeadFollowerRoomEntity(PumpkinHeadBoss boss, EnemyCombatSourceDescriptor source)
    : INativeEnemyRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
      INativeObjectGraphicsInitialization, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
      ITasEnemySlotIdentity, INativeBraceletRoomEntity, ISwordHittableRoomEntity,
      IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, IObjectCollisionHeightRoomEntity
{
    private Action<INativeBraceletRoomEntity>? _publish;
    private Player? _holder;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }
    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _swordCollision = itemCollisionType ?? SwordCollision.Type(state, level);
    public int CollisionZ => source.SubId == 2 ? boss.CollisionZ : boss.HeadZ;
    public Node2D? PresentationNode => null;
    public bool Finished => boss.IsDead;
    public bool UpdatesDuringDialogue => boss.IntroState(source.SubId) == 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => UpdatesDuringDialogue
        ? EnemyDefinitionDatabase.For(source.AssetRoot).GraphicsHeader(source.Id) : null;
    EnemyCombatSourceDescriptor? ITasEnemySlotIdentity.Source => source;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (UpdatesDuringDialogue) boss.UpdateFollowerIntro(source.SubId);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        boss.UpdateFollower(source.SubId, frame, () => _publish?.Invoke(this));
    public bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage, EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = false;
        if (source.SubId != 2 || !boss.GhostWeaponTargetActive ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(boss.CollisionBounds, bounds)) return false;
        var collision = ObjectCollisionDatabase.For(source.AssetRoot);
        if (!collision.EnemyEnabled(source.Id, _swordCollision)) return false;
        int effect = collision.Effect(source.CollisionMode, _swordCollision);
        if (effect == CollisionEffect.None) return true;
        if (effect != CollisionEffect.Effect21) throw new NotSupportedException($"Pumpkin ghost ENEMY $78 collision effect ${effect:x2}.");
        return MeleeReportsContact = boss.ApplyGhostSwordHit(bounds, damage);
    }
    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish) => _publish = publish;
    public bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        if (source.SubId != 3 || !boss.TryUseBracelet(player, releaseDirection)) return false;
        _holder = boss.HeadHeld ? player : null;
        return true;
    }
    public void UpdateHeldPosition(Player player)
    {
        if (_holder != player) return;
        if (!player.IsCarryingObject) { boss.TryUseBracelet(player, Vector2I.Zero); _holder = null; return; }
        boss.UpdateHeldHeadPosition(player);
    }
    public void OnRetired()
    {
        _holder?.EndCarriedObjectPose();
        _holder = null;
    }
    internal PumpkinHeadBoss Boss => boss;
    internal int SubId => source.SubId;
}
