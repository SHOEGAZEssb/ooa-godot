
namespace Oracles;

internal partial class ArmosCharacter : EnemyCharacter, ITerrainShadowSource
{
    int? ITerrainShadowSource.TerrainShadowZHigh => _state is ArmosState.ChoosingDirection or ArmosState.Moving ? 0 : null;
    internal override bool InitializationPending => _state == ArmosState.Uninitialized;
    private ArmosBehaviorProfile? _behaviorSourceCache;
    private ArmosBehaviorProfile _behavior => _behaviorSourceCache ??= ArmosBehaviorProfile.For(AssetRoot);
    private OracleRuntimeState _runtime = null!;
    private OracleRoomData _room = null!;
    private Action _roomTileChanged = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    internal const int KillOrder = 0xcfd0;
    internal bool Blue { get; private set; }
    private byte _startingTile;
    private int _replacementTile;
    private int _counter;
    private int _angle;
    private ArmosState _state;
    private bool _linkContactPending;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal ArmosState State => _state;
    internal int Counter => _counter;
    internal int Angle => _angle;
    internal int SpeedRaw => Blue ? _behavior.BlueSpeed : _behavior.SpeedRaw;
    internal int ActiveCollisionMode => Blue ? _behavior.BlueMode : _behavior.ActiveCollisionMode;
    internal bool StatueContactEnabled => _state is ArmosState.Waiting or ArmosState.Activating or ArmosState.Flickering;
    internal override bool CollisionEnabled =>
        (_state is ArmosState.ChoosingDirection or ArmosState.Moving) &&
        base.CollisionEnabled;

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        int replacementTile,
        OracleRuntimeState runtime,
        OracleRandom random,
        Action roomTileChanged, bool blue = false)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        Blue = blue;
        EnemyCharacterConfiguration configuration =
            EnemyCharacterConfiguration.FromImported(record) with
            {
                Palette = blue ? _behavior.BluePalette : _behavior.OamPalette,
                DamagePalette = blue ? 5 : 2
            };
        InitializeEnemy(position, configuration, deferNativeInitialization: true);
        _room = room;
        _replacementTile = replacementTile;
        _runtime = runtime;
        _random = random;
        _roomTileChanged = roomTileChanged;
        _movement = new EnemyTerrainMovement(this, room);
        // armos.s sends non-JUST_HIT recoil to the common terrain/hazard path.
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain,
            checksHazards: true, nativeSpeed: () => SpeedRaw);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
        _state = ArmosState.Uninitialized;
    }

    internal void UpdateFrame(Vector2 target = default)
    {
        if (IsDead)
            return;
        // armos.s handles JUST_HIT from Link differently from weapon hits:
        // the first touch activates a red statue, later touches retain normal AI.
        bool linkHit = NativeHitPending && _linkContactPending;
        _linkContactPending = false;
        if (BeginFrame(continueDuringJustHit: linkHit))
            return;
        if (!Blue && linkHit && _state == ArmosState.Waiting)
        {
            _state = ArmosState.Activating;
            return;
        }
        if (CheckHazards())
            return;

        switch (_state)
        {
            case ArmosState.Uninitialized:
                ConsumeNativeStandardInit(_random); // enemyStandardUpdate before armos_uninitialized.
                if (Blue) Health++;
                _state = ArmosState.Waiting;
                return;

            case ArmosState.Waiting:
                if (_runtime.ReadField("wcca2") == 0)
                {
                    if (!Blue || Math.Abs(target.X - Position.X) > 24 || Math.Abs(target.Y - Position.Y) > 24) return;
                    _startingTile = (byte)_room.GetPackedPosition(Position);
                }
                _state = ArmosState.Activating;
                return;

            case ArmosState.Activating:
                _state = ArmosState.Flickering;
                _counter = _behavior.ActivationCounter;
                Position += new Vector2(0, _behavior.ActivationYOffset);
                Visible = true;
                QueueRedraw();
                return;

            case ArmosState.Flickering:
                _counter--;
                if (_counter != 0)
                {
                    Visible = !Visible;
                    QueueRedraw();
                    return;
                }
                _state = ArmosState.ChoosingDirection;
                SetCollisionRadii(
                    _behavior.ActiveCollisionRadius,
                    _behavior.ActiveCollisionRadius);
                _room.SetPositionTileAndCollision(
                    Position,
                    (byte)_replacementTile,
                    null,
                    animationTick: 0);
                _roomTileChanged();
                Visible = true;
                QueueRedraw();
                return;

            case ArmosState.ChoosingDirection:
                if (Blue)
                {
                    var roll = _random.Next();
                    _counter = _behavior.BlueWaits[roll.High & 3];
                    _angle = (roll.Low & 3) == 0
                        ? (OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) & ObjectAngle.CardinalMask
                        : _random.NextCardinalAngle();
                    _state = ArmosState.Moving;
                    return;
                }
                // ecom_setRandomCardinalAngle masks A, the returned RNG byte;
                // H is only the intermediate 16-bit multiplication high byte.
                _angle = _random.NextCardinalAngle();
                _counter = _behavior.MovementCounter;
                _state = ArmosState.Moving;
                goto case ArmosState.Moving;

            case ArmosState.Moving:
                // armos_subid00_stateC reselects its direction immediately
                // when the common top-down wall probe returns Z.
                if (--_counter == 0 || !_movement.MoveUsingAdjacentWalls(
                        _angle, SpeedRaw, allowHoles: false, topDown: !Blue))
                {
                    _state = ArmosState.ChoosingDirection;
                    if (Blue) return;
                }
                AdvanceAnimation();
                return;
        }
    }

    internal void RecordDefeat()
    {
        if (!Blue || DiedInHazard) return;
        int slot = KillOrder;
        while (slot < KillOrder + 16 && _runtime.ReadWramByte(slot) != 0) slot++;
        if (slot == KillOrder + 16) throw new InvalidOperationException("ENEMY $1d:$81 kill buffer full.");
        _runtime.SetWramByte(slot, _startingTile);
    }

    internal void MarkNativeLinkContact()
    {
        _linkContactPending = true;
        DeferNativeHitStatus();
    }

    internal bool TakeArmoredHit() => AcceptArmoredSwordHit(0x1c);

    internal bool TakeDamageWithoutKnockback(Vector2 sourcePosition, int damage) =>
        TakeSwordHit(sourcePosition, damage);

}

internal enum ArmosState
{
    Uninitialized,
    Waiting = 8,
    Activating,
    Flickering,
    ChoosingDirection,
    Moving
}
