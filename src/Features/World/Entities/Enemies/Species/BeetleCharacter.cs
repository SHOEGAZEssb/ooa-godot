
namespace Oracles;

/// <summary>ENEMY_BEETLE $51:$01–$03, including ceiling and item-drop entries.</summary>
internal partial class BeetleCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => State == 0;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;

    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private byte[] _counters = null!;
    private Action<int> _playSound = null!;
    private Func<int> _cameraY = null!;
    private int _zFixed;
    private int _speedZ;
    private bool _collision;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle { get; private set; }
    internal int Speed { get; private set; }
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal override bool CollisionEnabled => base.CollisionEnabled && _collision;
    protected override Vector2 AnimationDrawOffset =>
        base.AnimationDrawOffset + new Vector2(0, _zFixed >> 8);

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, OracleRandom random, byte[] counters, Action<int> playSound, Func<int> cameraY)
    {
        AssetRoot = record.AssetRoot;
        if (record.Id != EnemyId.Beetle || record.SubId is not (1 or 2 or 3))
            throw new InvalidOperationException($"beetle.s: unsupported dynamic enemy ${record.Id:x2}:${record.SubId:x2}.");
        Record = record;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record));
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _counters = counters;
        _playSound = playSound;
        _cameraY = cameraY;
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain, checksHazards: true);
        ConfigureHazards(room, zPosition: () => _zFixed);
        Visible = false;
    }

    internal void UpdateFrame(Vector2 linkPosition, int linkDirection)
    {
        if (IsDead || BeginFrame() || State >= 0x0a && CheckHazards())
            return;
        switch (State)
        {
            case 0:
                _random.Next(); // enemyStandardUpdate@uninitialized publishes var3d before species state zero.
                State = 8;
                Speed = 0x14; // SPEED_80
                return;
            case 8:
                State = 9;
                Visible = true;
                if (Record.SubId == 1)
                {
                    _collision = true;
                    _zFixed = ZAboveScreen(_cameraY(), 8, _zFixed);
                    ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                    _playSound(SoundId.SndFallInHole);
                }
                else if (Record.SubId == 2)
                {
                    Counter = 30;
                    Angle = (OracleObjectMovement.Shared.RelativeAngle(
                        OracleObjectMath.ToPixelPosition(Position),
                        OracleObjectMath.ToPixelPosition(linkPosition)) + 4) & ObjectAngle.CardinalMask;
                }
                else
                {
                    _speedZ = -0x102;
                    Speed = 0x1e; // SPEED_c0
                    Angle = linkDirection * 8;
                }
                return;
            case 9 when Record.SubId == 1:
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x0e))
                {
                    _speedZ = 0;
                    State = 0x0a;
                    ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                    _playSound(SoundId.SndBombLand);
                    ChooseDirection();
                    AdvanceAnimation();
                }
                QueueRedraw();
                return;
            case 9 when Record.SubId == 2:
                if (--Counter == 0)
                {
                    State = 0x0a;
                    Counter = 1;
                    UpdateWandering();
                    return;
                }
                if (Counter == 22)
                    _collision = true;
                _movement.MoveAtAngle(Angle, Speed, allowHoles: true);
                AdvanceAnimation();
                return;
            case 9:
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x0e))
                {
                    int bouncedSpeed = -_speedZ >> 1;
                    if (bouncedSpeed > -0x80 || bouncedSpeed == 0)
                    {
                        State = 0x0a;
                        Speed = 0x14;
                        ChooseDirection();
                        return;
                    }
                    _speedZ = bouncedSpeed;
                    _playSound(SoundId.SndBombLand);
                }
                if ((_speedZ >> 8) == 0)
                    _collision = true;
                _movement.MoveAtAngle(Angle, Speed, allowHoles: false);
                QueueRedraw();
                return;
            case 0x0a:
                UpdateWandering();
                return;
            default:
                throw new InvalidOperationException($"beetle.s:$51:${Record.SubId:x2} unsupported state ${State:x2}.");
        }
    }

    internal void OnWeaponHit()
    {
        // enemyCode51: only subid $02 resets its walk state on JUST_HIT.
        if (Record.SubId != 2)
            return;
        State = 0x0a;
        Counter = 1;
    }

    private void UpdateWandering()
    {
        Counter = (Counter - 1) & 0xff;
        if (Counter == 0)
            ChooseDirection();
        _movement.MoveAtAngle(Angle, Speed, allowHoles: false);
        AdvanceAnimation();
    }

    private void ChooseDirection()
    {
        OracleRandomResult roll = _random.Next();
        Angle = roll.Low & 0x1c;
        Counter = _counters[roll.High & 7];
    }
}
