namespace Oracles;

// PART $3d: an arcing fire projectile followed by up to three ground-flame
// segments. The entrance ring uses the terminal segment and var03=1.
internal sealed partial class FrypolarFirePart : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IObjectCollisionHeightRoomEntity, IPostObjectLinkContactRoomEntity
{
    private readonly FrypolarFireSpawn _birth;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private int _state, _counter, _speed, _z, _speedZ;
    private bool _collision = true;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public int CollisionZ => _z >> 8;
    public bool UpdatesDuringDialogue => _state == 0;
    public bool UpdatesDuringRoomEntityFreeze => _state == 0;
    internal FrypolarFirePart(FrypolarFireSpawn birth, RoomEntityManager world, OracleRoomData room)
    {
        _birth = birth; _world = world; _room = room; _z = birth.ZHigh << 8;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(world.AssetRoot, "frypolar_fire"), birth.Position);
        Visible = false;
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        switch (_state)
        {
            case 0:
                _state = 1;
                _speed = 0x3c; _speedZ = _birth.SubId == 0 ? -0xc0 : -0x40;
                if (_birth.Intro)
                {
                    _state = 2; _collision = false; _counter = 30;
                    _world.OnSoundRequested(0x6f); SetAnimation(1);
                }
                Visible = true; ZIndex = ObjectDrawPriority.FromVisible(0xc1);
                return;
            case 1:
                if (!NativePartBoundary.IsInside(_room, Position, _birth.Angle, CommonEnemyBehavior.Shared.ProjectileBoundaryOffsets)) { Finished = true; return; }
                Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position), _speed, _birth.Angle).PrecisePosition;
                if (OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 0x0e))
                {
                    _state = 2; _counter = 160;
                    if (_birth.SubId < 3)
                        _world.TryCreatePart(new FrypolarFireSpawn(_birth.Parent, Position.Floor(), _birth.SubId + 1, _birth.Angle, false));
                    _world.OnSoundRequested(0x6f); SetAnimation(1); return;
                }
                break;
            case 2:
                if (--_counter == 0) { _counter = 20; _state = 3; SetAnimation(2); return; }
                break;
            case 3:
                if (--_counter == 0) { Finished = true; return; }
                break;
        }
        AdvanceAnimation();
    }
    public void HandleLinkContact(Player player)
    {
        if (!_collision || Finished || !player.EnemyContactHeightOverlaps(CollisionZ)) return;
        var radius = new Vector2(4, 5);
        if (player.NativeObjectVulnerable && player.OverlapsEnemyCollision(new Rect2(Position.Floor() - radius, radius * 2), CollisionZ))
            player.ApplyNativeLinkContactEffect(Position, 2, CollisionEffect.DamageLink, nativeContactMask: 1);
    }
    public override void _Draw()
    {
        if (Visible && !Finished) DrawTexture(CurrentTexture, CurrentDrawOffset + Vector2.Down * CollisionZ + TransitionDrawOffset);
    }
}

// PART $3e: ice pellet moves to Link's sampled position, freezes in place,
// can be melted by Ember Seeds or picked up for the native bracelet child.
internal sealed partial class FrypolarIcePart : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, INativeBraceletRoomEntity, IBraceletChildRoomEntity, ISeedCollisionTarget,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IObjectCollisionHeightRoomEntity
{
    private readonly FrypolarIceSpawn _birth;
    private readonly RoomEntityManager _world;
    private readonly NativeBraceletThrow _throw;
    private readonly BraceletGrabGeometry _grab;
    private Action<INativeBraceletRoomEntity>? _publish;
    private Player? _holder;
    private Vector2 _target;
    private int _state, _counter, _z, _radius = 2;
    private bool _melted, _rest, _justGrabbed;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => _state == 0;
    public bool UpdatesDuringRoomEntityFreeze => _state == 0;
    public int CollisionZ => _z >> 8;
    public NativeBraceletThrow NativeThrow => _throw;
    public bool ReservedBraceletChildActive => _throw.Active;
    private Rect2 Bounds => new(Position.Floor() - new Vector2(_radius, _radius), new Vector2(_radius * 2, _radius * 2));

    internal FrypolarIcePart(FrypolarIceSpawn birth, RoomEntityManager world, OracleRoomData room, BossBraceletData bracelet)
    {
        _birth = birth; _world = world; _z = birth.ZHigh << 8;
        _grab = bracelet.Grab;
        _throw = new(room, 0, () => _holder != null, () => _state == 2 && !_rest,
            () => Position, () => _z, CopyHeld, _ => _holder = null, () => _rest = true,
            (position, speed, angle) => NativeObjectMovement.ApplySpeed(world.RuntimeState, position, speed, angle),
            bracelet.Weights, bracelet.Bomb);
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(world.AssetRoot, "frypolar_ice"), birth.Position);
        Visible = false;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish)
    {
        _publish = publish;
        TreeExiting += () => { _holder?.EndCarriedObjectPose(); _holder = null; };
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (_birth.Parent.IsDead) { _world.TryCreatePuzzlePuff(Position); Finished = true; return; }
        switch (_state)
        {
            case 0:
                if (_birth.Intro) Freeze(30); else
                {
                    _state = 1;
                    _target = (frame.LinkTarget ?? frame.Player?.EnemyContactPosition ?? Position).Floor();
                    Visible = true; ZIndex = ObjectDrawPriority.FromVisible(0x83);
                }
                return;
            case 1:
                if (Math.Abs(Position.Floor().X - _target.X) <= 1 && Math.Abs(Position.Floor().Y - _target.Y) <= 1)
                    Freeze(160);
                else Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position),
                    0x50, OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), _target)).PrecisePosition;
                return;
            case 2:
                if (_justGrabbed) { _justGrabbed = false; return; }
                if (_throw.Active && _birth.Parent.TryHitByIce(Position)) { Finished = true; return; }
                if (_rest) { _world.TryCreatePuzzlePuff(Position); Finished = true; }
                return;
            case 3:
                if (--_counter == 0) { _state = 4; SetAnimation(2); return; }
                if (_melted) _publish?.Invoke(this); else AdvanceAnimation();
                break;
            case 4:
                if (AnimationParameter == 0xff) { Finished = true; return; }
                AdvanceAnimation(); break;
        }
        if (AnimationParameter < 3) _radius = FrypolarData.Shared.IceRadius(AnimationParameter);
    }

    private void Freeze(int counter)
    {
        _state = 3; _counter = counter;
        _world.OnSoundRequested(0xab); SetAnimation(1);
        Visible = true; ZIndex = ObjectDrawPriority.FromVisible(0x81);
    }

    public SeedHitResult ApplySeedHit(Rect2 bounds, Vector2 origin, int seedItem, ICollection<RoomEntitySpawn> spawns)
    {
        if (seedItem == ItemId.MysterySeed) throw new InvalidOperationException("PART $3e requires Mystery Seed's live collision type.");
        if (!SeedSatchelDatabase.For(AssetRoot).TryGet(seedItem, out var seed)) return SeedHitResult.None;
        return ApplySeedCollision(bounds, origin, seed, seed.Collision & ObjectCollisionFlags.TypeMask, spawns).Effect;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 origin, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns)
    {
        if (_state is not (1 or 3) || _melted || !RoomEntityManager.ObjectCollisionXYOverlaps(Bounds, hitbox))
            return default;
        if (collisionType != ItemCollisionType.MysterySeed) return new(true, SeedHitResult.None, false);
        _melted = true; _state = 3; _counter = 150; SetAnimation(3);
        return new(true, SeedHitResult.ActivateRandomSeed, false);
    }

    public bool TryUseBracelet(Player player, Vector2I direction)
    {
        int facing = OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector);
        if (_holder == player)
        {
            _throw.Begin(facing, direction == Vector2I.Zero ? 0xff :
                OracleObjectMath.StrictCardinalDirectionIndex(direction) * ObjectAngle.Right, RingEffects.UsesStrongThrow(player.Inventory));
            player.EndCarriedObjectPose(); return true;
        }
        if (!_melted || _state != 3 || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            !_grab.Overlaps(new(player.EnemyContactPosition - new Vector2(6, 6), new(12, 12)),
                player.EnemyContactZ, facing, Bounds, CollisionZ, false)) return false;
        _holder = player; _state = 2; _justGrabbed = true; _rest = false;
        player.BeginCarriedObjectPose(); return true;
    }
    private void CopyHeld(Vector2 xy, int height)
    {
        Position = OracleObjectMath.CopyPositionHighRetainingFraction(xy, Position);
        _z = (height << 8) | (_z & 255);
    }
    public void UpdateHeldPosition(Player player)
    {
        if (_holder != player) return;
        if (!player.IsCarryingObject) { _holder = null; _rest = true; return; }
        if (CarriedObjectMotion.ActiveLiftPose(player) is { } held) CopyHeld(held.Position, held.ZHigh);
        else _throw.Hold(player);
    }
    public void UpdateBraceletChild(Player player, bool frozen = false) => _throw.Update(_world.OnSoundRequested, frozen);
    public void WriteReservedBraceletAngle(int angle) => _throw.SetAngle(angle);
    public override void _Draw()
    {
        if (Visible && !Finished) DrawTexture(CurrentTexture, CurrentDrawOffset + Vector2.Down * CollisionZ + TransitionDrawOffset);
    }
}
