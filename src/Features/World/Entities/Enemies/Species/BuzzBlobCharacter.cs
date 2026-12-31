
namespace Oracles;

internal sealed partial class BuzzBlobCharacter : EnemyCharacter, ITerrainShadowSource
{
    int? ITerrainShadowSource.TerrainShadowZHigh => !InitializationPending ? BurnZFixed >> 8 : null;
    internal override bool InitializationPending => State == 0;
    private BuzzBlobBehaviorProfile? _behaviorSourceCache;
    private BuzzBlobBehaviorProfile _behavior => _behaviorSourceCache ??= BuzzBlobBehaviorProfile.For(AssetRoot);
    private ScentSeedAttraction? _scentCache;
    private ScentSeedAttraction _scent => _scentCache ??= new();
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private bool _shockPending;
    private bool _cukemanPending;
    private bool _burnCollisionDisabled;
    private int _stunCounter, _stunSpeedZ;
    internal int BurnZFixed { get; set; }
    internal int StunCounter => _stunCounter;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (BurnZFixed >> 8);
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle { get; private set; }
    internal int NativeSpeed => _behavior.Speed;
    internal int NativeFormAnimation => IsCukeman ? 2 : 0;
    internal bool IsCukeman { get; private set; }
    internal override bool CollisionEnabled => !_burnCollisionDisabled && !_shockPending && State != 0x0a && base.CollisionEnabled;

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _room = room;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        Visible = false;
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain, checksHazards: true);
    }

    internal bool BeginShock()
    {
        if (!CollisionEnabled || InvincibilityCounter != 0) return false;
        _shockPending = true;
        return true;
    }

    internal void QueueCukemanHit()
    {
        _cukemanPending = true;
        _stunCounter = 0;
        DeferNativeHitStatus();
    }

    internal void BeginSeedStatus(bool ember, int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember, damage);
        if (ember && Health == 0) _burnCollisionDisabled = true;
    }

    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    internal void ClearSeedStun() => _stunCounter = 0;

    internal void BecomeCukeman()
    {
        if (IsCukeman) return;
        IsCukeman = true;
        RestartAnimation(2);
    }

    internal int ChooseText() => _behavior.TextBase + (_random.Next().Value & _behavior.TextMask);

    internal void PrepareForScreenTransition()
    {
        if (State != 0) return;
        // enemyStandardUpdate seeds var3d before enemyCode18; scent steering
        // subsequently decrements that same byte, rather than starting at zero.
        _scent.Initialize(ConsumeNativeStandardInit(_random).Value);
        State = 8;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // ecom_setSpeedAndState8AndVisible: visiblec2.
        Visible = true;
    }

    internal void UpdateFrame(Vector2? scentTarget, int frameCounter = 0)
    {
        if (IsDead) return;
        // enemyCode18 observes the Mystery Seed's JUST_HIT bit on the
        // next ENEMY dispatch. Standard status clears it on that visit.
        if (BeginFrame())
        {
            if (_cukemanPending) { _cukemanPending = false; BecomeCukeman(); }
            return;
        }
        if (_burnCollisionDisabled && Health == 0)
        {
            // flame.s restores the zero health on its final PART visit.
            KillFromParent();
            BeginFrame(advanceInvincibility: false);
            return;
        }
        if (_stunCounter != 0 && !_shockPending)
        {
            int z = BurnZFixed;
            Position = EnemyStunMotion.Update(Position, State, frameCounter, ref _stunCounter, ref z, ref _stunSpeedZ);
            BurnZFixed = z;
            return;
        }
        if (CheckHazards()) return;
        if (_shockPending)
        {
            _shockPending = false;
            _stunCounter = 0;
            State = 0x0a;
            Counter = _behavior.ShockFrames;
            RestartAnimation(1);
            return;
        }
        if (State is not (0 or 0x0a) && scentTarget is { } target)
        {
            State = 4;
            Angle = _scent.UpdateAngle(Position, target, Angle, cardinal: true);
            _movement.MoveAtAngle(Angle, _behavior.Speed, allowHoles: false);
            AdvanceAnimation();
            return;
        }
        switch (State)
        {
            case 0:
                PrepareForScreenTransition();
                return;
            case 4:
                State = 8;
                break;
            case 8:
                OracleRandomResult result = _random.Next();
                Angle = result.High & _behavior.AngleMask;
                Counter = _behavior.DurationBase + (result.Low & _behavior.DurationMask);
                State = 9;
                break;
            case 9:
                if (--Counter == 0) { State = 8; break; }
                Angle = EnemyAdjacentWallResolver.Shared.BounceAngle(Position, Angle,
                    point => point.X < 0 || point.Y < 0 || point.X >= _room.Width ||
                        point.Y >= _room.Height || _room.IsSolid(point) ||
                        _room.GetTerrainInfo(point).Hazard == HazardType.Hole);
                Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), _behavior.Speed, Angle).PrecisePosition;
                break;
            case 0x0a:
                if (--Counter == 0)
                {
                    State = 8;
                    RestartAnimation(NativeFormAnimation);
                }
                break;
        }
        AdvanceAnimation();
    }
}
