
namespace Oracles;

internal sealed class PumpkinHeadBossRoomEntity : INativeEnemyRoomEntity, IFixedRoomEntity,
    ILinkContactEntity, ISwordHittableRoomEntity, ISeedHittableRoomEntity,
    IRoomEntityLifetime,
    IObjectCollisionHeightRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
    INativeObjectGraphicsInitialization, ITasEnemySlotIdentity, IPostObjectMeleeCollisionRoomEntity,
    ILinkSwordStateAwareRoomEntity, IThrownObjectCollisionRoomEntity
{
    private readonly PumpkinHeadBoss _boss;
    private readonly int _damage;
    private readonly EnemyCombatSourceDescriptor _source;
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
    public Node2D? PresentationNode => _boss.BodyRetired ? null : _boss;
    public bool Finished => _boss.BodyRetired || _boss.IsDead;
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
    public bool HasThrownObjectCollisionIdentity => true;
    public bool ApplyThrownObjectCollision(ReservedBraceletCollision thrown, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_boss.BodyTargetActive || !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, thrown.Z, thrown.Radius) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(_boss.CollisionBounds, thrown.Bounds)) return false;
        var collision = ObjectCollisionDatabase.For(_source.AssetRoot);
        int item = collision.ItemType(ItemId.Bracelet);
        if (!collision.EnemyEnabled(_source.Id, item)) return false;
        int effect = collision.Effect(_source.CollisionMode, item);
        if (effect == CollisionEffect.None) return true;
        if (effect == CollisionEffect.Effect1c) { _boss.PublishBodyDeflection(); return true; }
        if (effect != CollisionEffect.Effect21) throw new NotSupportedException($"Pumpkin body ENEMY $78 thrown collision effect ${effect:x2}.");
        return _boss.ApplyBodySwordHit(thrown.Bounds, thrown.Damage);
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

    public void SetTransitionDrawOffset(Vector2 offset) =>
        _boss.SetTransitionDrawOffset(offset);
}

// Each follower owns its ENEMY slot and state-zero admission. The encounter
// shares presentation and combat data with the body; shadow allocation never
// gates these two original handler visits.
internal sealed class PumpkinHeadFollowerRoomEntity(PumpkinHeadBoss boss, EnemyCombatSourceDescriptor source,
    RoomEntityManager world, OracleRoomData room, BossBraceletData data)
    : INativeEnemyRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
      INativeObjectGraphicsInitialization, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
      ITasEnemySlotIdentity, INativeBraceletRoomEntity, ISwordHittableRoomEntity,
      IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, IObjectCollisionHeightRoomEntity, IBraceletChildRoomEntity,
      IReservedBraceletCollisionRoomEntity, IThrownObjectCollisionRoomEntity,
      IRoomEnemyCounterEntity, IRoomEnemyOutcomeSource
{
    private Action<INativeBraceletRoomEntity>? _publish;
    private Player? _holder;
    private readonly NativeBraceletThrow? _throw = source.SubId == 3 ? new(room, 0,
        () => boss.HeadHeld, () => boss.HeadThrown, () => boss.HeadPosition, () => boss.HeadZFixed,
        boss.CopyHeadHigh, boss.ReleaseNativeHead, boss.FinishNativeHeadBounce, boss.ApplyNativeHeadMovement,
        data.Weights, data.Bomb) : null;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }
    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _swordCollision = itemCollisionType ?? SwordCollision.Type(state, level);
    public int CollisionZ => source.SubId == 2 ? boss.CollisionZ : boss.HeadZ;
    private bool _presentationTransferred, _outcomeTaken;
    public Node2D? PresentationNode => source.SubId == 2 && boss.BodyRetired ? boss : null;
    public bool Finished => boss.IsDead || source.SubId == 3 && boss.HeadRetired;
    public bool CountsAsEnemy => source.SubId == 2 && !boss.IsDead;
    public bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        outcome = default;
        if (source.SubId != 2 || !boss.IsDead || _outcomeTaken) return false;
        _outcomeTaken = true;
        outcome = RoomEnemyOutcome.BossTeardown(killableEnemyIndex: 0);
        return true;
    }
    public bool UpdatesDuringDialogue => boss.IntroState(source.SubId) == 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => UpdatesDuringDialogue
        ? EnemyDefinitionDatabase.For(source.AssetRoot).GraphicsHeader(source.Id) : null;
    EnemyCombatSourceDescriptor? ITasEnemySlotIdentity.Source => source;
    public void SetTransitionDrawOffset(Vector2 offset) { if (PresentationNode != null) boss.SetTransitionDrawOffset(offset); }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (UpdatesDuringDialogue) boss.UpdateFollowerIntro(source.SubId);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (PresentationNode != null && !_presentationTransferred)
        {
            world.RebindTransferredPresentation(this);
            _presentationTransferred = true;
        }
        boss.UpdateFollower(source.SubId, frame, () => _publish?.Invoke(this), spawns);
    }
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
        if (_throw is null) return false;
        if (_holder == player)
        {
            _throw.Begin(CarriedObjectMotion.DirectionIndex(player.FacingVector),
                releaseDirection == Vector2I.Zero ? 0xff : CarriedObjectMotion.DirectionIndex(releaseDirection) * 8,
                RingEffects.UsesStrongThrow(player.Inventory));
            player.EndCarriedObjectPose();
            _holder = null;
            return true;
        }
        if (!boss.TryBeginHeadGrab(player)) return false;
        // checkGrabbableObjects sets enabled bit 1 on the actual held
        // ENEMY, independently of the reserved Bracelet ITEM's throw bit.
        // Pumpkin's grabbed/released/at-rest handlers retain this byte
        // until its native physical slot is deleted.
        if (world.EnemySlots.ReadPublishedEnabled(this) is byte enabled)
            world.EnemySlots.PublishNativeEnabled(world.EnemySlots.IndexOf(this), (byte)(enabled | 2));
        _holder = player;
        return true;
    }
    public void UpdateHeldPosition(Player player)
    {
        if (_holder != player || _throw is null) return;
        if (!player.IsCarryingObject) { TryUseBracelet(player, Vector2I.Zero); return; }
        if (player.BraceletEntityOffset is Vector2I offset)
            boss.CopyHeadHigh(new((byte)((int)player.Position.X + offset.X), (byte)(int)player.Position.Y), (sbyte)(player.EnemyContactZ + offset.Y));
        else _throw.Hold(player.Position, player.EnemyContactZ, player.CarriedObjectAnimationFrame == 0 ? 2 : 3,
            CarriedObjectMotion.DirectionIndex(player.FacingVector));
    }
    public bool ReservedBraceletChildActive => _throw?.Active == true;
    public NativeBraceletThrow? NativeThrow => _throw;
    public void WriteReservedBraceletAngle(int angle) => _throw?.SetAngle(angle);
    public void UpdateBraceletChild(Player player, bool frozen = false)
    {
        if (!frozen && _holder == player && !player.IsCarryingObject) TryUseBracelet(player, Vector2I.Zero);
        _throw?.Update(world.OnSoundRequested, frozen);
    }
    public bool TryGetReservedBraceletCollision(out ReservedBraceletCollision collision)
    {
        collision = default;
        if (_throw?.Active != true) return false;
        var size = boss.HeadCollisionBounds.Size;
        collision = new(new(_throw.Position.Floor() - size / 2, size), _throw.ZFixed >> 8,
            data.Bracelet.CollisionZRadius, data.Bracelet.Damage);
        return true;
    }
    public bool HasThrownObjectCollisionIdentity => true;
    public bool ApplyThrownObjectCollision(ReservedBraceletCollision thrown, ICollection<RoomEntitySpawn> spawns)
    {
        if (source.SubId != 2 || !boss.GhostWeaponTargetActive ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, thrown.Z, thrown.Radius) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(boss.CollisionBounds, thrown.Bounds)) return false;
        var collision = ObjectCollisionDatabase.For(source.AssetRoot);
        int item = collision.ItemType(ItemId.Bracelet);
        if (!collision.EnemyEnabled(source.Id, item)) return false;
        int effect = collision.Effect(source.CollisionMode, item);
        if (effect == CollisionEffect.None) return true;
        if (effect != CollisionEffect.Effect21) throw new NotSupportedException($"Pumpkin ghost ENEMY $78 thrown collision effect ${effect:x2}.");
        return boss.ApplyGhostSwordHit(thrown.Bounds, thrown.Damage);
    }
    public void OnRetired()
    {
        _holder?.EndCarriedObjectPose();
        _holder = null;
        _throw?.Cancel();
    }
    internal PumpkinHeadBoss Boss => boss;
    internal int SubId => source.SubId;
}
