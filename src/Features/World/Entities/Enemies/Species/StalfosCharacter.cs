
namespace Oracles;

/// <summary>Common ENEMY_STALFOS $31, including subid $02's dodge and bone attack.</summary>
public partial class StalfosCharacter : EnemyCharacter, ISwitchHookEnemy, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == StalfosState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private StalfosBehaviorProfile? _behaviorSourceCache;
    private StalfosBehaviorProfile _behavior => _behaviorSourceCache ??= StalfosDatabase.For(AssetRoot).Behavior;
    private OracleRandom _random = null!;
    private StalfosState _state;
    private int _counter1;
    private int _angle;
    private int _nativeSpeedRaw;
    private int _zFixed;
    private int _speedZ;
    private int _stunCounter;
    private bool _burnCollisionDisabled;
    private bool _jumpCollision = true;
    private EnemyTerrainMovement _movement = null!;
    private Action<int> _sound = static _ => { };
    internal int ZFixed { get => _zFixed; set => _zFixed = value; }
    internal int StunCounter => _stunCounter;
    internal int SpeedZ => _speedZ;
    // Dodge ascent and the native hook/burn effects clear collisionType
    // bit7 itself, independently of the object's draw visibility.
    internal override bool NativeCollisionEnabled => base.NativeCollisionEnabled &&
        !_burnCollisionDisabled && _jumpCollision && _state != StalfosState.SwitchHook;
    internal int SwitchHookSubstate { get; private set; }
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + new Vector2(0, _zFixed >> 8);

    public StalfosRecord Record { get; private set; }
    internal StalfosState State => _state;
    internal int Counter1 => _counter1;
    internal int Angle => _angle;
    internal int NativeSpeed => InitializationPending ? 0 : _nativeSpeedRaw;
    internal int CurrentAnimationFrame => AnimationFrame;
    // Both ROMs use visiblec2 on initialization/landing and visiblec1
    // for the jump. The live draw bucket and terrain effect callback
    // are the actual renderer state; the source has no normal flicker.
    internal int NativeVisibleFlags => Visible ? 0xc0 | ObjectDrawPriority.ToVisibleBucket(ZIndex) : 0;

    internal void Initialize(
        StalfosRecord record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int>? sound = null, int zHigh = 0)
    {
        AssetRoot = record.AssetRoot;
        if (record.SubId is not (0 or 2 or 3))
            throw new ArgumentOutOfRangeException(
                nameof(record), record.SubId,
                "ENEMY_STALFOS supports imported subids $00, $02 and $03.");

        Record = record;
        _random = random;
        _sound = sound ?? (static _ => { });
        _movement = new EnemyTerrainMovement(this, room);
        _state = StalfosState.Uninitialized;
        _nativeSpeedRaw = record.SpeedRaw;
        _zFixed = zHigh << 8;

        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromSprite(record.AssetRoot,
                record.Health,
                record.CollisionRadiusX,
                record.CollisionRadiusY,
                record.SpriteName,
                new[] { record.WalkAnimation, record.JumpAnimation },
                record.TileBase,
                record.Palette), deferNativeInitialization: true,
            animationNativeCursors: StalfosDatabase.For(record.AssetRoot).AnimationCursors(record.SubId));
        Visible = false;
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true, nativeSpeed: () => _nativeSpeedRaw);
        ConfigureHazards(room, zPosition: () => _zFixed);
    }

    internal bool UpdateFrame(Vector2 linkPosition, bool itemStarted = false,
        Func<bool>? canSpawnPart = null, Vector2? cachedLinkTarget = null, int frameCounter = 0)
    {
        if (IsDead)
            return false;
        bool stunned = !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter, ref _stunCounter, ref _zFixed, ref _speedZ);
        if (BeginFrame() || stunned)
            return false;
        if (_burnCollisionDisabled && Health == 0)
        {
            // flame.s restores the zero health on its final PART visit;
            // this next ENEMY visit runs the ordinary shared death lifecycle.
            KillFromParent();
            BeginFrame(advanceInvincibility: false);
            return false;
        }
        if (CheckHazards())
            return false;

        if (_state == StalfosState.Uninitialized)
            ConsumeNativeStandardInit(_random); // native properties and var3d precede the dodge gate.
        if (Record.SubId != 0 && itemStarted && _state < StalfosState.Jumping &&
            Math.Abs(OracleObjectPosition.HighByte(linkPosition.X) - OracleObjectPosition.HighByte(Position.X)) +
            Math.Abs(OracleObjectPosition.HighByte(linkPosition.Y) - OracleObjectPosition.HighByte(Position.Y)) < _behavior.DodgeDistance)
        {
            _state = StalfosState.Jumping;
            _nativeSpeedRaw = _behavior.JumpSpeedRaw;
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
            _speedZ = _behavior.JumpSpeedZ;
            _jumpCollision = false;
            // despite its name, ecom_updateCardinalAngleAwayFromTarget does
            // not round: it XORs the full objectGetAngleTowardEnemyTarget.
            _angle = OracleObjectMovement.Shared.RelativeAngle(Position, cachedLinkTarget ?? linkPosition) ^ ObjectAngle.HalfTurn;
            SetAnimation(1);
            Visible = true;
            _sound(SoundId.SndEnemyJump);
            return false;
        }

        // stalfos_checkSubid3StompsLink runs before choosing a walk or decrementing its timer.
        const int stompRange = 0x1c, stompSpeedZ = -0x240, hangUpdates = 8, recoveryUpdates = 30, fallPixels = 3;
        if (Record.SubId == 3 && _state is StalfosState.Deciding or StalfosState.Walking &&
            Math.Abs((int)Position.X - (int)linkPosition.X) + Math.Abs((int)Position.Y - (int)linkPosition.Y) < stompRange)
        {
            _state = StalfosState.StompRise;
            _nativeSpeedRaw = ObjectSpeed.Speed180;
            _speedZ = stompSpeedZ;
            _angle = OracleObjectMovement.Shared.RelativeAngle(Position, cachedLinkTarget ?? linkPosition);
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
            SetAnimation(1);
            _sound(SoundId.SndEnemyJump);
            return false;
        }
        switch (_state)
        {
            case StalfosState.SwitchHook:
                if (SwitchHookSubstate == 0) SwitchHookSubstate = 1;
                else if (SwitchHookSubstate == 3 &&
                    OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x20))
                {
                    _jumpCollision = true;
                    _state = StalfosState.Deciding;
                }
                QueueRedraw();
                return false;
            case StalfosState.Uninitialized:
                _state = StalfosState.Deciding;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                Visible = true;
                return false;

            case StalfosState.Deciding:
                // state $08 always consumes this first 1-in-8 attack roll.
                // Subid $00 cannot shoot, so every result falls through to
                // the shared random-walk selection and its second RNG call.
                int attackRoll = _random.Next().Value;
                if (Record.SubId == 2 && (attackRoll & _behavior.BoneChanceMask) == 0)
                {
                    _state = StalfosState.Firing;
                    return false;
                }
                BeginRandomWalk(cachedLinkTarget ?? linkPosition);
                return false;

            case StalfosState.Walking:
                _counter1 = (_counter1 - 1) & 0xff;
                if (_counter1 == 0)
                    _state = StalfosState.Deciding;
                _movement.MoveBouncingOffWallsAndHoles(ref _angle, Record.SpeedRaw);
                QueueRedraw();
                AdvanceAnimation();
                return false;
            case StalfosState.Jumping:
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _behavior.JumpGravity))
                {
                    _state = StalfosState.Deciding;
                    _nativeSpeedRaw = Record.SpeedRaw;
                    SetAnimation(0);
                    ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                }
                else
                {
                    if ((_speedZ >> 8) == 0) _jumpCollision = true;
                    _movement.MoveAtAngle(_angle, _behavior.JumpSpeedRaw, allowHoles: true);
                }
                QueueRedraw();
                return false;
            case StalfosState.Firing:
                bool spawned = canSpawnPart?.Invoke() ?? true;
                BeginRandomWalk(cachedLinkTarget ?? linkPosition);
                return spawned;
            case StalfosState.StompRise:
                OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _behavior.JumpGravity);
                if ((_speedZ >> 8) != 0)
                    _movement.MoveAtAngle(_angle, ObjectSpeed.Speed180, allowHoles: false);
                else
                {
                    _counter1 = hangUpdates;
                    _state = StalfosState.StompHang;
                }
                QueueRedraw();
                return false;
            case StalfosState.StompHang:
                if (--_counter1 == 0) _state = StalfosState.StompFall;
                return false;
            case StalfosState.StompFall:
                _zFixed += fallPixels << 8;
                if (_zFixed >= 0)
                {
                    _zFixed &= 0xff;
                    ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                    _state = StalfosState.StompRecovery;
                    _counter1 = recoveryUpdates;
                }
                QueueRedraw();
                return false;
            case StalfosState.StompRecovery:
                if (--_counter1 == 0) BeginRandomWalk(cachedLinkTarget ?? linkPosition);
                return false;
        }
        return false;
    }

    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !IsDead && !DiedInHazard &&
        _state == StalfosState.SwitchHook && SwitchHookSubstate < 3;
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition)
    {
        KnockbackCounter = 0;
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), linkPosition.Floor()) ^ ObjectAngle.HalfTurn;
        _state = StalfosState.SwitchHook;
        SwitchHookSubstate = 0;
    }
    /// <inheritdoc/>
    public void CopySwitchHookPosition(Vector2 position, int zHigh)
    {
        Position = position.Floor() + Position - Position.Floor();
        _zFixed = (zHigh << 8) | (_zFixed & 0xff);
        QueueRedraw();
    }
    public void SwapSwitchHook() => SwitchHookSubstate = 2;
    public void ReleaseSwitchHook()
    {
        if (SwitchHookHeld) SwitchHookSubstate = 3;
    }

    internal void BeginSeedStatus(bool ember, int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember, damage);
        if (ember && Health == 0) _burnCollisionDisabled = true;
    }

    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    internal void EnterGaleState() { _state = (StalfosState)5; _stunCounter = 0; }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (IsDead || !CollisionEnabled || InvincibilityCounter > 0)
            return false;
        return ApplyDamage(damage, invincibilityFrames: 0);
    }

    private void BeginRandomWalk(Vector2 linkPosition)
    {
        OracleRandomResult result = _random.Next();
        _counter1 = _behavior.MoveCounterBase +
            (result.Value & _behavior.MoveCounterMask);
        _angle = (result.Low & 0x0f) == 1
            ? OracleObjectMovement.Shared.RelativeAngle(Position, linkPosition)
            : result.High & 0x1f;
        _state = StalfosState.Walking;
        _nativeSpeedRaw = Record.SpeedRaw;
        RestartAnimation(0);
    }
}

internal enum StalfosState
{
    Uninitialized = 0,
    SwitchHook = 3,
    Deciding = 8,
    Walking = 9,
    Jumping = 11,
    Firing = 12,
    StompRise = 13,
    StompHang = 14,
    StompFall = 15,
    StompRecovery = 16
}
