namespace Oracles;

internal sealed class CarryableBossRoomEntity(CarryableBossCharacter actor, EnemyCombatSourceDescriptor source,
    RoomEntityManager world, OracleRoomData room, BossBraceletData data)
    : CombatEnemyRoomEntityAdapter<CarryableBossCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, actor, EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id, source.SubId).DamageQuarters,
            actor.TakeSwordHit, actor.TakeBurnHit, actor.AcceptedSwordHit, world.OnSoundRequested, deathPuffAllowed: () => false,
            acceptedHitSound: SoundId.SndBossDamage,
            completedOutcome: () => actor.OrdinaryDeath ? RoomEnemyOutcome.EnemyDie(source.KillableEnemyIndex)
                : RoomEnemyOutcome.BossTeardown(source.KillableEnemyIndex)), collisionZ: () => actor.ZFixed >> 8),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, INativeBraceletRoomEntity, IBraceletChildRoomEntity,
        IReservedBraceletCollisionRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    // Native melee compares the sword against the actor after its own
    // movement, including the final downward Z increment of airborne bosses.
    public bool MeleeReportsContact { get; private set; }

    public override bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = base.ApplySwordHit(bounds, origin, damage, strength, spawns);
        if (MeleeReportsContact) Entity.DeferNativeHitStatus();
        return MeleeReportsContact;
    }

    public override bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = false;
        int? effect = WeaponCollisionEffect(collisionType, bounds);
        if (effect is null) return false;
        if (effect == CollisionEffect.None) return true;
        if (effect == CollisionEffect.SwordNoKnockback)
            return ApplySwordHit(bounds, origin, damage, EnemyKnockbackStrength.Normal, spawns);
        return base.ApplyMeleeItemCollision(collisionType, bounds, origin, damage, spawns);
    }

    // omuai.s switches Enemy.enemyCollisionMode on surfacing and landing.
    private const int OmuaiGrabbableMode = 0x59;
    public override int DimitriCollisionMode => Entity is OmuaiCharacter { Grabbable: true }
        ? OmuaiGrabbableMode : base.DimitriCollisionMode;

    private Player? _holder;
    private Action<INativeBraceletRoomEntity>? _publish;
    private readonly NativeBraceletThrow _throw = new(room, actor.Weight,
        () => actor.State == 2 && actor.Substate < 2, () => actor.State == 2 && actor.Substate == 2,
        () => actor.Position, () => actor.ZFixed, actor.CopyHeld, actor.Release, actor.Land, actor.ApplyMovementSpeed,
        data.Weights, data.Bomb);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame, spawns, () => _publish?.Invoke(this), Drop);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("ITEM_BRACELET $16: room initialization requires Link.");
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null) throw new InvalidOperationException("ITEM_BRACELET $16: room initialization requires Link.");
        if (Entity.InitializationPending) UpdateFrame(new(player, 0, false), spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish)
    {
        _publish = publish;
        Entity.TreeExiting += Drop;
    }
    private void Drop()
    {
        if (_holder is null) return;
        _holder.EndCarriedObjectPose();
        _holder = null;
        Entity.Land();
    }
    public bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        int facing = CarriedObjectMotion.DirectionIndex(player.FacingVector);
        if (_holder == player)
        {
            _throw.Begin(facing, releaseDirection == Vector2I.Zero ? 0xff : CarriedObjectMotion.DirectionIndex(releaseDirection) * 8,
                RingEffects.UsesStrongThrow(player.Inventory));
            player.EndCarriedObjectPose();
            _holder = null;
            return true;
        }
        if (!Entity.Grabbable || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            !data.Grab.Overlaps(new(player.EnemyContactPosition - new Vector2(6,6), new(12,12)),
                player.EnemyContactZ, facing, Entity.CollisionBounds, CollisionZ, Entity.NativeHitPending)) return false;
        Entity.BeginGrab();
        _holder = player;
        player.BeginCarriedObjectPose();
        return true;
    }
    public void UpdateHeldPosition(Player player)
    {
        if (_holder != player) return;
        if (!player.IsCarryingObject) { Drop(); return; }
        if (player.BraceletEntityOffset is Vector2I offset)
            Entity.CopyHeld(new((byte)((int)player.Position.X + offset.X), (byte)(int)player.Position.Y), (sbyte)(player.EnemyContactZ + offset.Y));
        else _throw.Hold(player.Position, player.EnemyContactZ, player.CarriedObjectAnimationFrame == 0 ? 2 : 3,
            CarriedObjectMotion.DirectionIndex(player.FacingVector));
    }
    public void UpdateBraceletChild(Player player, bool frozen = false)
    {
        if (!frozen && _holder is not null && !_holder.IsCarryingObject) Drop();
        _throw.Update(world.OnSoundRequested, frozen);
    }
    public bool ReservedBraceletChildActive => _throw.Active;
    public NativeBraceletThrow NativeThrow => _throw;
    public void WriteReservedBraceletAngle(int angle) => _throw.SetAngle(angle);
    public bool TryGetReservedBraceletCollision(out ReservedBraceletCollision collision)
    {
        var size = Entity.CollisionBounds.Size;
        collision = new(new(_throw.Position.Floor() - size / 2, size), _throw.ZFixed >> 8, data.Bracelet.CollisionZRadius, data.Bracelet.Damage);
        return _throw.Active;
    }
}
