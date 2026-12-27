namespace Oracles;

// PART $3f:$00 shares the cannon's bounce, flashing animation and blast.
internal sealed partial class SeasonsKeepBomb : CannonBombRoomEntity, INativeBraceletRoomEntity,
    IBraceletChildRoomEntity, IBoomerangCollisionRoomEntity, IObjectCollisionHeightRoomEntity
{
    internal enum Step { Initial, Raised, Carried, Thrown, Ground, Blast, KnockedLoose, Delay, Wall }
    private const int Part = 0x3f, FlashLimit = 8, PlatformY = 0x30, Weight = 0;
    private const int LaunchZ = -0x200, EscapeZ = -0x240, EscapeDelay = 7, CenterX = 0x50;
    private const int EscapeRight = 7, EscapeLeft = ObjectAngle.FullTurn - EscapeRight;
    private readonly SeasonsKingMoblin _king;
    private readonly NativeBraceletThrow _throw;
    private readonly BraceletGrabGeometry _grab;
    private Action<INativeBraceletRoomEntity>? _publish;
    private Player? _holder;
    private int _delay;
    private bool _rest, _hit, _justGrabbed;
    internal Step Current { get => (Step)PartState; private set => PartState = (int)value; }
    internal bool InHand => Current == Step.Raised;
    internal bool Exploding => Current == Step.Blast;
    public int CollisionZ => ZFixed >> 8;
    private Rect2 Bounds => new(Position.Floor() - _data.BombRadius, _data.BombRadius * 2);

    internal SeasonsKeepBomb(SeasonsKingMoblin king, MoblinCannonData data, RoomEntityManager world,
        OracleRoomData room, BossBraceletData bracelet) : base(king.Position.Floor(), data, world)
    {
        _king = king;
        king.Bomb = this;
        _grab = bracelet.Grab;
        _throw = new(room, Weight, () => _holder != null, () => Current == Step.Carried && !_rest,
            () => Position, () => ZFixed, CopyHeld, _ => _holder = null, () => _rest = true,
            (position, speed, angle) => NativeObjectMovement.ApplySpeed(world.RuntimeState, position, speed, angle),
            bracelet.Weights, bracelet.Bomb);
    }

    internal void ThrowFromPlatform() => Current = Step.Thrown;
    internal void ThrowAtWall()
    {
        const int lift = 16;
        Current = Step.KnockedLoose;
        Position = new(Position.X, (int)_king.Position.Y - lift);
    }

    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_hit) { _hit = false; Explode(); }
        switch (Current)
        {
            case Step.Initial:
                Current = Step.Raised;
                Angle = ObjectAngle.Down;
                _speedZ = LaunchZ;
                Visible = true;
                return;
            case Step.Raised: return;
            case Step.Thrown:
                if (!Bounce(ObjectSpeed.Speed140, audible: true)) return;
                Current = Step.Ground;
                goto case Step.Ground;
            case Step.Carried:
                // @justGrabbed consumes the first visit without advancing the fuse.
                if (_justGrabbed) { _justGrabbed = false; return; }
                if (_rest)
                {
                    Current = Step.Ground;
                    ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                    goto case Step.Ground;
                }
                if (_throw.Active && Position.Y < PlatformY && CollisionZ == 0) _throw.SlowOnPlatform();
                TickFuse(FlashLimit);
                return;
            case Step.Ground:
                TickFuse(FlashLimit);
                if (!Exploding) _publish?.Invoke(this);
                return;
            case Step.Blast: base.UpdateFrame(frame, spawns); return;
            case Step.KnockedLoose:
                Current = Step.Delay;
                _speedZ = EscapeZ;
                _delay = EscapeDelay;
                Angle = _king.Position.X < CenterX ? EscapeRight : EscapeLeft;
                return;
            case Step.Delay:
                if (--_delay != 0) return;
                Current = Step.Wall;
                goto case Step.Wall;
            case Step.Wall:
                if (Bounce(ObjectSpeed.Speedc0, audible: false)) Explode();
                return;
        }
    }

    private protected override void HitParent(int radius) =>
        _king.HitByBlast(new(Position.Floor() - Vector2.One * radius, Vector2.One * (radius * 2)));

    private protected override void Explode()
    {
        _throw.Cancel();
        Drop();
        base.Explode();
    }

    public BoomerangCollisionResponse ApplyBoomerangCollision(BoomerangItem item, ICollection<RoomEntitySpawn> spawns)
    {
        var collisions = ObjectCollisionDatabase.For(AssetRoot);
        if (!item.CollisionEnabled || Finished || _hit || Current is not (Step.Ground or Step.Thrown or Step.Carried) ||
            !collisions.PartEnabled(Part, item.CollisionType) ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, item.ZHigh, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Bounds, item.CollisionBounds)) return default;
        _hit = item.CollisionType == collisions.ItemType(ItemId.Boomerang);
        return new(true, true);
    }

    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish)
    {
        _publish = publish;
        TreeExiting += Drop;
    }

    private void Drop()
    {
        _holder?.EndCarriedObjectPose();
        _holder = null;
        _rest = true;
    }

    public bool TryUseBracelet(Player player, Vector2I direction)
    {
        int facing = CarriedObjectMotion.DirectionIndex(player.FacingVector);
        if (_holder == player)
        {
            _throw.Begin(facing, direction == Vector2I.Zero ? 0xff :
                CarriedObjectMotion.DirectionIndex(direction) * ObjectAngle.Right, RingEffects.UsesStrongThrow(player.Inventory));
            player.EndCarriedObjectPose();
            return true;
        }
        if (Current != Step.Ground || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            !_grab.Overlaps(new(player.EnemyContactPosition - new Vector2(6,6), new(12,12)),
                player.EnemyContactZ, facing, Bounds, CollisionZ, _hit)) return false;
        Current = Step.Carried;
        _justGrabbed = true;
        _holder = player;
        _rest = false;
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
        player.BeginCarriedObjectPose();
        return true;
    }

    private void CopyHeld(Vector2 xy, int height)
    {
        Position = xy.Floor() + Position - Position.Floor();
        _zFixed = (height << 8) | (_zFixed & 255);
        QueueRedraw();
    }

    public void UpdateHeldPosition(Player player)
    {
        if (_holder != player) return;
        if (!player.IsCarryingObject) { Drop(); return; }
        if (player.BraceletEntityOffset is Vector2I offset)
            CopyHeld(new((byte)((int)player.Position.X + offset.X), (byte)(int)player.Position.Y), (sbyte)(player.EnemyContactZ + offset.Y));
        else _throw.Hold(player.Position, player.EnemyContactZ, player.CarriedObjectAnimationFrame == 0 ? 2 : 3,
            CarriedObjectMotion.DirectionIndex(player.FacingVector));
    }

    public void UpdateBraceletChild(Player player, bool frozen = false) => _throw.Update(_world.OnSoundRequested, frozen);
    public NativeBraceletThrow NativeThrow => _throw;
    public bool ReservedBraceletChildActive => _throw.Active;
    public void WriteReservedBraceletAngle(int angle) => _throw.SetAngle(angle);
}
