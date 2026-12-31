
namespace Oracles;

/// <summary>Link contact queues attachment for later enemy dispatch. Contact alone does not establish a hold.</summary>
public partial class GelCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == GelState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private GelBehaviorProfile? _behaviorSourceCache;
    private GelBehaviorProfile _behavior => _behaviorSourceCache ??= GelZolDatabase.For(AssetRoot).Gel;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private EnemyVerticalMotion _verticalMotion = null!;
    private GelState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private int _nativeDrawOrder = 2;
    internal int NativeVisibleFlags => (Visible ? 0x80 : 0) | 0x40 | _nativeDrawOrder;
    private bool _collisionEnabled;
    private bool _linkContactPending;
    internal bool LinkContactPending => _linkContactPending;
    internal bool AttachmentRestrictionActive { get; private set; }
    internal void ClearAttachmentRestriction() => AttachmentRestrictionActive = false;

    public bool IsAttached => !IsDead && _state == GelState.Attached;
    internal ImportedEnemyDefinition Definition { get; private set; }
    internal GelState State => _state;
    internal int Counter2 => _counter2;
    internal int Counter1 => _counter1;
    internal int Angle => _angle;
    internal int ZFixed => _verticalMotion.ZFixed;
    internal int CurrentAnimationFrame => AnimationFrame;
    internal override bool CollisionEnabled =>
        _collisionEnabled && base.CollisionEnabled;
    protected override bool DrawsAnimation => !IsDead && Visible;
    protected override Vector2 AnimationDrawOffset =>
        new(-16, -16 + (_verticalMotion.ZFixed >> 8));

    internal void Initialize(
        ImportedEnemyDefinition definition,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = definition.AssetRoot;
        Definition = definition;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _verticalMotion = new EnemyVerticalMotion(this, _behavior.Gravity);
        _state = GelState.Uninitialized;
        _collisionEnabled = false;

        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition), deferNativeInitialization: true);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain);
        ConfigureHazards(
            room,
            animateWhileFallingInHole: false,
            zPosition: () => _verticalMotion.ZFixed);
        Visible = false;
    }

    internal void InitializeStateZero()
    {
        if (!InitializationPending) return;
        ConsumeNativeStandardInit(_random); // enemyStandardUpdate initializes properties and var3d before enemyCode43.
        _state = GelState.Waiting;
        _counter1 = _behavior.InitialWaitFrames;
        _collisionEnabled = true;
        _nativeDrawOrder = 2;
        ZIndex = ObjectDrawPriority.FromVisible(_nativeDrawOrder); // enemyCode43: visiblec2.
        Visible = true;
        RestartAnimation(0);
    }

    internal void UpdateFrame(
        Vector2 linkPosition,
        int linkAngle,
        bool anyButtonJustPressed,
        Vector2? angleTarget = null)
    {
        AttachmentRestrictionActive = false;
        if (IsDead)
            return;
        if (InitializationPending)
        {
            InitializeStateZero();
            return;
        }
        if (BeginFrame(continueDuringHitAndKnockback: true))
            return;
        if (CheckHazards())
            return;

        if (_linkContactPending)
        {
            _linkContactPending = false;
            _state = GelState.Attached;
            _counter2 = _behavior.AttachedFrames;
            RestartAnimation(1);
            return; // gel_stateC does not copy Link or publish wccd8 yet.
        }

        if (_state == GelState.Attached)
        {
            // gel_stateD copies only w1Link.xh/yh; the Gel keeps its own fractions.
            Position = linkPosition.Floor() + (Position - Position.Floor());
            _counter2--;
            if (_counter2 <= 0)
            {
                BeginHop(linkAngle >= 0x80 ? _random.Next().Value & ObjectAngle.Mask : linkAngle ^ 0x10);
                return;
            }
            if (anyButtonJustPressed)
                _counter2 = Math.Max(1, _counter2 - 3);
            if ((_counter2 & 0x03) == 0)
            {
                // gel_stateD XORs the low three priority bits; the renderer
                // consumes the actual low two bits for its draw bucket.
                _nativeDrawOrder ^= 7;
                ZIndex = ObjectDrawPriority.FromVisible(_nativeDrawOrder);
            }
            AttachmentRestrictionActive = true;
            AdvanceAnimation();
            QueueRedraw();
            return;
        }

        switch (_state)
        {
            case GelState.Waiting:
                AdvanceAnimation();
                if (--_counter1 > 0)
                    return;
                if ((_random.Next().Value & 0x07) == 0)
                {
                    _state = GelState.Shaking;
                    _counter1 = _behavior.PrepareHopFrames;
                    RestartAnimation(2);
                }
                else
                {
                    _state = GelState.Inching;
                    _counter1 = _behavior.InchFrames;
                    _angle = OracleObjectMovement.Shared.RelativeAngle(
                        Position, angleTarget ?? linkPosition);
                }
                return;

            case GelState.Inching:
                _movement.MoveAtAngle(
                    _angle, _behavior.InchSpeedRaw, allowHoles: false);
                AdvanceAnimation();
                if (--_counter1 > 0)
                    return;
                _state = GelState.Waiting;
                _counter1 = _behavior.InitialWaitFrames;
                return;

            case GelState.Shaking:
                AdvanceAnimation();
                if (--_counter1 > 0)
                    return;
                BeginHop(OracleObjectMovement.Shared.RelativeAngle(
                    Position, angleTarget ?? linkPosition));
                return;

            case GelState.Hopping:
                _movement.MoveAtAngle(
                    _angle, _behavior.HopSpeedRaw, allowHoles: true);
                if (!_verticalMotion.Update())
                    return;
                _state = GelState.Waiting;
                _counter1 = _behavior.InitialWaitFrames;
                _collisionEnabled = true;
                _nativeDrawOrder = 2;
                ZIndex = ObjectDrawPriority.FromVisible(_nativeDrawOrder); // gel_stateB landing: visiblec2.
                RestartAnimation(0);
                return;
        }
    }

    internal void QueueLinkContact()
    {
        if (IsDead || IsAttached || _linkContactPending)
            return;
        // collisionEffect38 clears collision, writes counter1=$60 and only
        // the high Z byte, then publishes ENEMYDMG_1c/Link JUST_HIT. The next
        // enemy dispatch initializes stateC; attachment follows in stateD.
        _linkContactPending = true;
        _counter1 = 0x60;
        _verticalMotion.ZFixed &= 0xff;
        _collisionEnabled = false;
    }

    internal bool TakeBoomerangHit(Vector2 origin, int damage)
    {
        if (!TakeDeferredNoKnockbackHit(origin, damage)) return false;
        DeferNativeHitStatus();
        return true;
    }

    internal bool TakeSomariaHit(Vector2 sourcePosition, int damage)
    {
        if (!TakeDeferredNoKnockbackHit(sourcePosition, damage)) return false;
        ApplySwordKnockback(sourcePosition, EnemyKnockbackStrength.Normal);
        DeferNativeHitStatus();
        return true;
    }

    internal bool TakeSwordHit(int damage)
    {
        if (IsDead || !CollisionEnabled || InvincibilityCounter > 0 || IsAttached)
            return false;
        return ApplyDamage(damage, invincibilityFrames: 0);
    }

    internal void SetStateForValidation(
        GelState state,
        int counter1 = 0,
        int counter2 = 0,
        int animation = -1)
    {
        _state = state;
        _counter1 = counter1;
        _counter2 = counter2;
        if (animation >= 0)
            RestartAnimation(animation);
    }

    private void BeginHop(int angle)
    {
        _state = GelState.Hopping;
        _verticalMotion.SpeedZ = _behavior.InitialSpeedZ;
        _angle = angle & ObjectAngle.Mask;
        // gel_beginHop does not alter collisionType. A Gel hopping normally
        // therefore stays enabled, while a Gel whose Link collision disabled
        // it stays disabled until state $0b restores bit 7 on landing.
        _nativeDrawOrder = 1;
        ZIndex = ObjectDrawPriority.FromVisible(_nativeDrawOrder); // gel_beginHop: visiblec1.
        RestartAnimation(0);
    }


}

internal enum GelState
{
    Uninitialized = 0,
    Waiting = 8,
    Inching = 9,
    Shaking = 10,
    Hopping = 11,
    Attached = 13
}
