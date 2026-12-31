
namespace Oracles;

internal partial class MoblinBoomerangProjectile : TransitionOffsetNode2D
{
    private MoblinBoomerangBehaviorProfile? _behaviorSourceCache;
    private MoblinBoomerangBehaviorProfile _behavior => _behaviorSourceCache ??= BoomerangMoblinDatabase.For(AssetRoot).Projectile;
    private readonly BoomerangMoblinCharacter _owner;
    private readonly OracleRoomData _room;
    private readonly EnemyAnimationPlayer _animation;
    private readonly OracleRuntimeState? _movementMemory;
    private int _angle;
    private int _counter;
    private int _speedCounter;
    private int _speed;
    private bool _initialized;
    private int _reactionMask;
    private bool _returning;
    private HostileProjectileContact _pendingContact;
    private int _invincibilityCounter;

    internal MoblinBoomerangProjectile(
        BoomerangMoblinCharacter owner,
        OracleRoomData room,
        Vector2 position,
        int angle,
        EnemyProjectileVisualRecord visual,
        OracleRuntimeState? movementMemory = null, int? nativeParentAddress = null)
    {
        AssetRoot = visual.AssetRoot;
        _owner = owner;
        NativeParentAddress = nativeParentAddress;
        _room = room;
        _movementMemory = movementMemory;
        Position = position.Floor(); // ecom_spawnProjectile copies high Y/X into a fresh PART.
        _angle = angle;
        _animation = new EnemyAnimationPlayer(this, visual.Animations.Length);
        _animation.Load(
            EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),
            visual.Animations,
            visual.TileBase,
            visual.Palette,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        _animation.SetAnimation(0);
        Visible = false; // partCode21 publishes OAM on its first handler visit.
    }

    internal bool Finished { get; private set; }
    internal bool InitializationPending => !_initialized;
    private int _nativeVisibleFlags;
    internal int NativeVisibleFlags => _nativeVisibleFlags;
    internal int NativeRenderOamFlags =>
        (PartGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0x21) & 0xf8) | _animation.BasePalette;
    internal override void ClearNativeScrollVisibility()
    {
        _nativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }
    internal int Counter => _counter;
    internal int SpeedRaw => _speed;
    internal bool Returning => _returning;
    internal int NativeState => !_initialized ? 0 : _returning ? 2 : 1;
    internal int NativeAngle => _angle;
    internal int NativeCounter2 => _speedCounter;
    internal int NativeAnimationCounter => _initialized ? _animation.RemainingUpdates : 0;
    internal int NativeAnimationParameter => _initialized ? _animation.CurrentParameter : 0;
    internal int NativeInvincibility => _invincibilityCounter;
    internal bool NativeHitPending => _pendingContact != HostileProjectileContact.None;
    internal int? NativeParentAddress { get; }
    internal int? NativeCollisionRadius => _initialized ? _behavior.CollisionRadius : null;
    internal int? NativeReactionMask => _initialized && !Finished ? _reactionMask : null;
    internal int? NativeDamage => _initialized ? unchecked((byte)(-2 * _behavior.DamageQuarters)) : null;
    internal Rect2 CollisionBounds => new(
        Position - Vector2.One * _behavior.CollisionRadius,
        Vector2.One * (_behavior.CollisionRadius * 2));

    internal void UpdateFrame(Player player, int frameCounter)
    {
        if (Finished)
            return;
        if (_owner.IsDead)
        {
            Finish(returned: false);
            return;
        }
        if (!_initialized)
        {
            // partCode21 state 0 initializes but does not move.
            _initialized = true;
            _reactionMask = HostileProjectileLifecycle.StandardPartReactionMask;
            _counter = _behavior.OutboundFrames;
            _speedCounter = _behavior.DecelerationInterval;
            _speed = _behavior.InitialSpeedRaw;
            Visible = true;
            _nativeVisibleFlags = 0x81;
            QueueRedraw();
            return;
        }
        if (_invincibilityCounter < 0) _invincibilityCounter++;
        // partCode21 only changes the state for a shield collision ($01-$03).
        // Body contact leaves the ordinary outbound update intact.
        if (_pendingContact == HostileProjectileContact.Shield) BeginReturn();
        _pendingContact = HostileProjectileContact.None;
        if (!_returning)
        {
            // state 1 checks the current quarter-tile collision and decrements
            // counter1 before changing speed or applying movement.
            bool blocked = _room.HasSimpleCollision(Position, _movementMemory);
            if (!blocked && _counter != 0) _counter--;
            if (blocked || _counter == 0)
            {
                BeginReturn();
            }
            else
            {
                _speedCounter = (_speedCounter - 1) & 255;
                if (_speedCounter == 0)
                {
                    _speedCounter = _behavior.DecelerationInterval;
                    if (_speed >= _behavior.SpeedStepRaw) _speed -= _behavior.SpeedStepRaw;
                }
                Move();
            }
        }
        else
        {
            if ((frameCounter & _behavior.ReturnAccelerationMask) == 0)
            {
                int candidate = (_speed + _behavior.SpeedStepRaw) & 255;
                // func_541a rejects the addition at $50; an early return
                // can already have speed $50 and must retain it.
                if (candidate < _behavior.ReturnMaximumSpeedRaw + _behavior.SpeedStepRaw)
                    _speed = candidate;
            }
            _angle = OracleObjectMovement.Shared.RelativeAngle(
                Position, _owner.Position);
            int radius = _behavior.CatchRadius;
            if ((byte)(OracleObjectPosition.HighByte(Position.X)-OracleObjectPosition.HighByte(_owner.Position.X)+radius) < radius*2+1 &&
                (byte)(OracleObjectPosition.HighByte(Position.Y)-OracleObjectPosition.HighByte(_owner.Position.Y)+radius) < radius*2+1)
            {
                Finish(returned: true);
                return;
            }
            Move();
        }
        _animation.Advance();
        QueueRedraw();
    }

    internal void HandleLinkContact(Player player)
    {
        if (Finished || !_initialized || _invincibilityCounter != 0 || NativeHitPending) return;
        _pendingContact = HostileProjectileLifecycle.ResolveLinkContact(player, CollisionBounds,
            Position, 0, _behavior.DamageQuarters, RingDamageSource.Generic, _reactionMask);
        if (_pendingContact == HostileProjectileContact.Shield) _invincibilityCounter = -28;
    }

    public override void _Draw()
    {
        if (Finished)
            return;
        DrawTexture(
            _animation.CurrentTexture,
            new Vector2(-16, -16) + TransitionDrawOffset);
    }

    internal void BeginReturn() => _returning = true;
    private void Move() => Position = NativeObjectMovement.ApplySpeed(
        _movementMemory, OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;

    private void Finish(bool returned)
    {
        if (returned)
            _owner.ReturnBoomerang();
        Finished = true;
        Visible = false;
    }
}
