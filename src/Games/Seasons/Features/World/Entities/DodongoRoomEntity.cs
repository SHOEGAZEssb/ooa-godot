namespace Oracles;

internal sealed class DodongoRoomEntity(DodongoCharacter actor, EnemyCombatSourceDescriptor source,
    RoomEntityManager world, OracleRoomData room, DodongoData data)
    : CombatEnemyRoomEntityAdapter<DodongoCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, actor, EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id, source.SubId).DamageQuarters,
            actor.TakeSwordHit, actor.TakeBurnHit, (_, _) => { }, world.OnSoundRequested, deathPuffAllowed: () => false,
            completedOutcome: () => RoomEnemyOutcome.BossTeardown(source.KillableEnemyIndex)), collisionZ: () => actor.ZFixed >> 8),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, INativeBraceletRoomEntity, IBraceletChildRoomEntity,
        IReservedBraceletCollisionRoomEntity
{
    private Player? _holder;
    private Action<INativeBraceletRoomEntity>? _publish;
    private readonly NativeBraceletThrow _throw = new(room, 2,
        () => actor.State == 2 && actor.Substate < 2, () => actor.State == 2 && actor.Substate == 2,
        () => actor.Position, () => actor.ZFixed, actor.CopyHeld, actor.Release, actor.Land, actor.ApplyMovementSpeed,
        data.Weights, data.Bomb);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame, spawns, () => _publish?.Invoke(this), Drop);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("dodongo.s: room initialization requires Link.");
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is null) throw new InvalidOperationException("dodongo.s: room initialization requires Link.");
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
        if (Entity.State != 13 || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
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
    public void WriteReservedBraceletAngle(int angle) => _throw.SetAngle(angle);
    public bool TryGetReservedBraceletCollision(out ReservedBraceletCollision collision)
    {
        var size = Entity.CollisionBounds.Size;
        collision = new(new(_throw.Position.Floor() - size / 2, size), _throw.ZFixed >> 8, data.Bracelet.CollisionZRadius, data.Bracelet.Damage);
        return _throw.Active;
    }
}
