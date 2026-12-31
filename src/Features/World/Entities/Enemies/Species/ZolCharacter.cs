
namespace Oracles;

/// <summary>A red Zol can enter the split state on a hit but die before that state dispatches.</summary>
public partial class ZolCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == ZolState.Uninitialized;

    private bool _terrainEffectsEnabled;
    int? ITerrainShadowSource.TerrainShadowZHigh => _terrainEffectsEnabled ? ZFixed >> 8 : null;
    // The green emergence and red initialization set visiblec2. The
    // red jump uses c1, and objectSetInvisible retains the low bits.
    internal int NativeVisibleFlags => !_terrainEffectsEnabled ? 0 :
        (Visible ? 0x80 : 0) | 0x40 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal override void ClearNativeScrollVisibility()
    {
        _terrainEffectsEnabled = false;
        base.ClearNativeScrollVisibility();
    }
    private void ShowWithTerrainEffects(int priority)
    {
        _terrainEffectsEnabled = true;
        ZIndex = priority;
        Visible = true;
    }

    internal int NativeSpeed { get; private set; }
    private ZolBehaviorProfile? _behaviorSourceCache;
    private ZolBehaviorProfile _behavior => _behaviorSourceCache ??= GelZolDatabase.For(AssetRoot).Zol;
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private EnemyVerticalMotion _verticalMotion = null!;
    private ZolState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private bool _collisionEnabled;
    private bool _damageHitPending;
    private int _stunCounter;
    internal int StunCounter => _stunCounter;
    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    private bool _emergeSoundPlayed;
    private Action<int> _sound = static _ => { };

    internal ImportedEnemyDefinition Record { get; private set; }
    internal ZolState State => _state;
    // Both variant jump tables start at native state $08.
    internal int NativeState => (int)_state >= (int)ZolState.RedWaiting ? (int)_state - 8 : (int)_state;
    internal int NativeAngle => _angle;
    internal int NativeEmergenceLatch => _emergeSoundPlayed ? 1 : 0;
    internal int Counter1 => _counter1;
    internal int Counter2 => _counter2;
    internal bool DamageHitPending => _damageHitPending;
    internal override bool NativeHitPending => _damageHitPending || base.NativeHitPending;
    private protected override void ClearNativeHitStatus()
    {
        _damageHitPending = false;
        base.ClearNativeHitStatus();
    }
    internal int ZFixed => _verticalMotion.ZFixed;
    internal int SpeedZ => _verticalMotion.SpeedZ;
    internal override bool NativeCollisionEnabled =>
        _collisionEnabled && base.NativeCollisionEnabled;
    protected override bool DrawsAnimation => !IsDead && Visible;
    protected override Vector2 AnimationDrawOffset =>
        new(-16, -16 + (_verticalMotion.ZFixed >> 8));

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int>? sound = null)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _room = room;
        _random = random;
        _sound = sound ?? (static _ => { });
        _movement = new EnemyTerrainMovement(this, room);
        _verticalMotion = new EnemyVerticalMotion(this, _behavior.Gravity);

        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true,
            animationNativeCursors: EnemyDefinitionDatabase.For(record.AssetRoot).AnimationCursors(record.Id, record.SubId));
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true,
            nativeSpeed: () => NativeSpeed);
        ConfigureHazards(
            room,
            animateWhileFallingInHole: false,
            zPosition: () => _verticalMotion.ZFixed);

        _state = ZolState.Uninitialized;
        _collisionEnabled = false;
        _terrainEffectsEnabled = false;
        Visible = false;
    }

    internal void InitializeState()
    {
        if (_state != ZolState.Uninitialized) return;
        ConsumeNativeStandardInit(_random); // shared native properties and var3d before enemyCode34.
        NativeSpeed = Record.SubId == 0 ? _behavior.GreenHopSpeedRaw : _behavior.RedInitialSpeedRaw;
        if (Record.SubId == 0)
        {
            _state = ZolState.GreenHidden;
            _collisionEnabled = false;
            Visible = false;
            RestartAnimation(0);
        }
        else
        {
            _state = ZolState.RedWaiting;
            _counter1 = _behavior.RedInitialWaitFrames;
            _collisionEnabled = true;
            ShowWithTerrainEffects(ObjectDrawPriority.BehindLinkZIndex);
            RestartAnimation(4);
        }
        QueueRedraw();
    }

    internal UpdateEvent UpdateFrame(Vector2 linkPosition, int frameCounter = 0, Vector2? linkTarget = null)
    {
        if (_state == ZolState.Uninitialized)
        {
            InitializeState();
            return UpdateEvent.None;
        }
        if (_damageHitPending)
        {
            ConsumeNativeHitStatus();
            AdvanceInvincibilityCounter();
            // zol.s: a weapon's JUST_HIT selects the red split state and returns.
            // A lethal hit dispatches enemyDie before that state can run.
            if (Record.SubId == 1) _state = ZolState.RedSplitting;
            return UpdateEvent.None;
        }
        if (IsDead)
            return UpdateEvent.None;
        bool stunned = !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
        {
            int z = _verticalMotion.ZFixed, speedZ = _verticalMotion.SpeedZ;
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter,
                ref _stunCounter, ref z, ref speedZ);
            _verticalMotion.ZFixed = z;
            _verticalMotion.SpeedZ = speedZ;
            QueueRedraw();
        }
        // zol.s red Link-body JUST_HIT runs its ordinary state; green returns.
        // weapon hits select the split state in the separate branch above.
        if (BeginFrame(continueDuringJustHit: Record.SubId == 1) || CheckHazards() || stunned) return UpdateEvent.None;

        switch (_state)
        {
            case ZolState.GreenHidden:
                if (ManhattanDistance(Position, linkPosition) >=
                    _behavior.WakeDistance)
                    return UpdateEvent.None;
                _verticalMotion.SpeedZ = _behavior.InitialSpeedZ;
                _counter2 = _behavior.GreenHopCount;
                _state = ZolState.GreenEmerging;
                ShowWithTerrainEffects(ObjectDrawPriority.BehindLinkZIndex);
                return UpdateEvent.None;

            case ZolState.GreenEmerging:
                if (AnimationParameter == 0)
                {
                    AdvanceAnimation();
                    return UpdateEvent.None;
                }
                if (!_emergeSoundPlayed)
                {
                    _emergeSoundPlayed = true;
                    _sound(SoundId.SndEnemyJump);
                }
                if (!_verticalMotion.Update())
                    return UpdateEvent.None;
                _state = ZolState.GreenWaiting;
                _counter1 = _behavior.GreenWaitFrames;
                _collisionEnabled = true;
                RestartAnimation(1);
                return UpdateEvent.None;

            case ZolState.GreenWaiting:
                if (--_counter1 > 0)
                    return UpdateEvent.None;
                _state = ZolState.GreenHopping;
                _verticalMotion.SpeedZ = _behavior.InitialSpeedZ;
                _angle = OracleObjectMovement.Shared.RelativeAngle(
                    Position, linkTarget ?? linkPosition);
                RestartAnimation(2);
                _sound(SoundId.SndEnemyJump);
                AdvanceAnimation(); // stateA falls through to zol_animate.
                return UpdateEvent.None;

            case ZolState.GreenHopping:
                _movement.MoveAtAngle(
                    _angle, _behavior.GreenHopSpeedRaw, allowHoles: true);
                if (!_verticalMotion.Update())
                    return UpdateEvent.None;
                _counter1 = _behavior.GreenWaitFrames;
                _counter2--;
                if (_counter2 > 0)
                {
                    _state = ZolState.GreenWaiting;
                    RestartAnimation(1);
                }
                else
                {
                    _state = ZolState.GreenDisappearing;
                    _collisionEnabled = false;
                    RestartAnimation(3);
                }
                return UpdateEvent.None;

            case ZolState.GreenDisappearing:
                if (AnimationParameter == 0)
                {
                    AdvanceAnimation();
                    return UpdateEvent.None;
                }
                _state = ZolState.GreenGone;
                _counter1 = _behavior.HiddenWaitFrames;
                _emergeSoundPlayed = false;
                Visible = false;
                RestartAnimation(0);
                return UpdateEvent.None;

            case ZolState.GreenGone:
                if (--_counter1 > 0)
                    return UpdateEvent.None;
                _state = ZolState.GreenHidden;
                RestartAnimation(0);
                return UpdateEvent.None;

            case ZolState.RedWaiting:
                if (--_counter1 > 0)
                {
                    AdvanceAnimation();
                    return UpdateEvent.None;
                }
                if ((_random.Next().Value & 0x07) == 0)
                {
                    _state = ZolState.RedShaking;
                    _counter1 = _behavior.RedShakeFrames;
                    RestartAnimation(5);
                }
                else
                {
                    _state = ZolState.RedSliding;
                    NativeSpeed = _behavior.RedSlideSpeedRaw;
                    _counter1 = _behavior.RedSlideFrames;
                    _angle = OracleObjectMovement.Shared.RelativeAngle(
                        Position, linkTarget ?? linkPosition);
                    AdvanceAnimation();
                }
                return UpdateEvent.None;

            case ZolState.RedSliding:
                _movement.MoveAtAngle(
                    _angle, _behavior.RedSlideSpeedRaw, allowHoles: false);
                BounceOffScreenBoundary();
                AdvanceAnimation();
                if (--_counter1 > 0)
                    return UpdateEvent.None;
                _state = ZolState.RedWaiting;
                _counter1 = _behavior.RedWaitFrames;
                return UpdateEvent.None;

            case ZolState.RedShaking:
                if (--_counter1 > 0)
                {
                    AdvanceAnimation();
                    return UpdateEvent.None;
                }
                _state = ZolState.RedHopping;
                ShowWithTerrainEffects(ObjectDrawPriority.InFrontOfLinkZIndex);
                NativeSpeed = _behavior.RedHopSpeedRaw;
                _verticalMotion.SpeedZ = _behavior.InitialSpeedZ;
                _angle = OracleObjectMovement.Shared.RelativeAngle(
                    Position, linkTarget ?? linkPosition);
                RestartAnimation(2);
                _sound(SoundId.SndEnemyJump);
                return UpdateEvent.None;

            case ZolState.RedHopping:
                _movement.MoveAtAngle(
                    _angle, _behavior.RedHopSpeedRaw, allowHoles: true);
                if (!_verticalMotion.Update())
                    return UpdateEvent.None;
                _state = ZolState.RedWaiting;
                ShowWithTerrainEffects(ObjectDrawPriority.BehindLinkZIndex);
                _counter1 = _behavior.RedWaitFrames;
                RestartAnimation(4);
                return UpdateEvent.None;

            case ZolState.RedSplitting:
                _state = ZolState.RedSplitDelay;
                _counter2 = _behavior.SplitDelayFrames;
                _collisionEnabled = false;
                Visible = false;
                return UpdateEvent.BeginSplit;

            case ZolState.RedSplitDelay:
                if (--_counter2 > 0)
                    return UpdateEvent.None;
                Finish();
                return UpdateEvent.SpawnGels;
        }

        return UpdateEvent.None;
    }

    internal bool TakeSwitchHookHit(Vector2 linkPosition, int damage)
        => TakeSwordHit(linkPosition, damage);

    internal bool TakeSomariaHit(Vector2 sourcePosition, int damage)
    {
        if (!TakeSwordHit(sourcePosition, damage)) return false;
        // block column$15 uses ENEMYDMG_04 rather than the sword's
        // ENEMYDMG_0c. JUST_HIT still selects the red split state, but its
        // eleven recoil updates precede that state's dispatch (or death).
        ApplySwordKnockback(sourcePosition, EnemyKnockbackStrength.Normal);
        return true;
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage) =>
        TakeDeferredNoKnockbackHit(sourcePosition, damage);

    internal override bool TakeDeferredNoKnockbackHit(Vector2 sourcePosition, int damage)
    {
        // collisionEffect0b is shared by sword, bomb, thrown object and
        // other weapon columns. Every accepted damage hit must select the
        // same Zol JUST_HIT path, even when the shared effect calls this
        // primitive directly instead of TakeSwordHit.
        if (!base.TakeDeferredNoKnockbackHit(sourcePosition, damage)) return false;
        _damageHitPending = true;
        return true;
    }

    internal override bool TakeBurnHit(int damage)
    {
        if (IsDead || !CollisionEnabled || _state is
            ZolState.RedSplitting or ZolState.RedSplitDelay)
        {
            return false;
        }
        Health = Math.Max(0, Health - Math.Max(1, damage));
        if (Health == 0)
            Finish();
        return true;
    }

    internal void SetStateForValidation(
        ZolState state,
        int counter1 = 0,
        int counter2 = 0,
        int animation = -1,
        bool collisionEnabled = true)
    {
        _state = state;
        _counter1 = counter1;
        _counter2 = counter2;
        _collisionEnabled = collisionEnabled;
        Visible = true;
        if (animation >= 0)
            RestartAnimation(animation);
    }

    private void BounceOffScreenBoundary()
    {
        bool hitHorizontal = Position.X <= 5 || Position.X >= _room.Width - 6;
        bool hitVertical = Position.Y <= 4 || Position.Y >= _room.Height - 7;
        if (hitHorizontal)
            _angle = (0x20 - _angle) & ObjectAngle.Mask;
        if (hitVertical)
            _angle = (0x10 - _angle) & ObjectAngle.Mask;
    }

    private static int ManhattanDistance(Vector2 first, Vector2 second) =>
        Mathf.Abs(Mathf.FloorToInt(first.X) - Mathf.FloorToInt(second.X)) +
        Mathf.Abs(Mathf.FloorToInt(first.Y) - Mathf.FloorToInt(second.Y));
}

internal enum ZolState
{
    Uninitialized = 0,
    GreenHidden = 8,
    GreenEmerging = 9,
    GreenWaiting = 10,
    GreenHopping = 11,
    GreenDisappearing = 12,
    GreenGone = 13,
    RedWaiting = 16,
    RedSliding = 17,
    RedShaking = 18,
    RedHopping = 19,
    RedSplitting = 20,
    RedSplitDelay = 21
}

internal enum UpdateEvent
{
    None,
    BeginSplit,
    SpawnGels
}
