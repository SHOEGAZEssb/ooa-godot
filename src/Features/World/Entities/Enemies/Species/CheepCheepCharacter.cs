
namespace Oracles;

/// <summary>ENEMY_CHEEP_CHEEP $2c: parameterized horizontal/vertical patrol.</summary>
internal partial class CheepCheepCharacter : EnemyCharacter
{
    internal override bool InitializationPending => State == 0;
    private static CheepCheepBehaviorProfile Behavior => CommonEnemyMotion.Shared.CheepCheep;
    private Vector2 _precisePosition;
    private int _travelCounter;
    private OracleRandom _random = null!;
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle { get; private set; }
    internal int NativeTravelCounter => _travelCounter;
    internal int NativeSpeed => State == 0 ? 0 : Behavior.SpeedRaw;

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, int distance, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _random = random;
        _precisePosition = position;
        _travelCounter = distance;
        State = Counter = Angle = ObjectAngle.Up;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain,
            precisePosition: () => _precisePosition,
            setPrecisePosition: value =>
            {
                _precisePosition = value;
                Position = OracleObjectMath.ToPixelPosition(value);
            });
        Visible = false;
    }

    internal void UpdateFrame()
    {
        // enemyCode2c falls through to normal patrol on ENEMYSTATUS_JUST_HIT.
        if (IsDead || BeginFrame(continueDuringJustHit: true)) return;
        switch (State)
        {
            case 0:
                PrepareForScreenTransition();
                return;
            case 8:
                State = 9;
                Angle = Record.SubId == 0 ? ObjectAngle.Left : ObjectAngle.Down;
                // both subid state-8 handlers double var03 as an eight-bit add.
                _travelCounter = (_travelCounter * 2) & 0xff;
                Counter = _travelCounter;
                return;
            case 9:
                Counter = (Counter - 1) & 0xff;
                if (Counter == 0)
                {
                    Counter = Behavior.RestFrames;
                    State = 10;
                }
                // the zero-counter update still moves; ordinary swimming has
                // no terrain, boundary, gravity, scent, or RNG calls.
                Position = ApplyMovementSpeed(
                    ref _precisePosition, Behavior.SpeedRaw, Angle);
                AdvanceAnimation();
                return;
            case 10:
                Counter = (Counter - 1) & 0xff;
                if (Counter != 0)
                {
                    AdvanceAnimation();
                    return;
                }
                Counter = _travelCounter;
                State = 9;
                Angle ^= 0x10;
                SetAnimation(AnimationIndex ^ 1);
                return;
        }
    }

    internal void PrepareForScreenTransition()
    {
        if (State != 0) return;
        ConsumeNativeStandardInit(_random);
        State = 8;
        Visible = true;
        QueueRedraw();
    }
}
