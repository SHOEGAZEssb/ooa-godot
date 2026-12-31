
namespace Oracles;

internal partial class LeeverCharacter : EnemyCharacter
{
    internal override bool InitializationPending => _state == LeeverState.Uninitialized;
    private static LeeverBehaviorProfile Behavior => CommonEnemyMotion.Shared.Leever;
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private LeeverState _state;
    private int _counter;
    private int _angle;
    private bool _collisionEnabled;
    private bool _emergenceComplete;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal LeeverState State => _state;
    internal int Counter => _counter;
    // The actual source set/res of collisionType bit7 follows emergence
    // and sinking, not whether the sprite happens to be visible.
    internal override bool NativeCollisionEnabled =>
        _collisionEnabled && base.NativeCollisionEnabled;

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _room = room;
        _random = random;
        _state = LeeverState.Uninitialized;
        _collisionEnabled = false;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true);
        Visible = false;
    }

    internal void UpdateFrame(
        Vector2 linkPosition,
        Vector2I linkFacing,
        int frameCounter,
        Vector2? enemyTarget = null)
    {
        if (IsDead || BeginFrame())
            return;
        if (CheckHazards())
            return;

        switch (_state)
        {
            case LeeverState.Uninitialized:
                PrepareForScreenTransition();
                return;

            case LeeverState.Underground:
                _counter = (_counter - 1) & 0xff;
                if (_counter != 0)
                    return;

                // ecom_decCounter1 leaves hl on counter1; the source
                // increments it back to one before retrying a rejected cell.
                _counter = 1;
                if (!TryChooseSpawnPosition(
                    linkPosition, linkFacing, frameCounter, out Vector2 spawn))
                {
                    return;
                }

                // objectSetShortPosition writes high Y/X only.
                Position = spawn + Position - Position.Floor();
                _state = LeeverState.Emerging;
                _emergenceComplete = false;
                RestartAnimation(0);
                Visible = true;
                QueueRedraw();
                return;

            case LeeverState.Emerging:
                if (_emergenceComplete)
                {
                    _state = LeeverState.Chasing;
                    _collisionEnabled = true;
                    _angle = CardinalAngleToward(enemyTarget ?? linkPosition);
                    _counter =
                        (_random.Next().Value & Behavior.ChaseCounterMask) +
                        Behavior.ChaseCounterBase;
                    AdvanceAnimation();
                    return;
                }

                int previousFrame = AnimationFrame;
                AdvanceAnimation();
                if (previousFrame != 0 && AnimationFrame == 0)
                {
                    // animation $00 runs into animation $01 in ROM data. The
                    // imported animation is bounded at its label, so select
                    // the same first walking frame explicitly on the wrap.
                    RestartAnimation(1);
                    _emergenceComplete = true;
                }
                return;

            case LeeverState.Chasing:
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                {
                    BeginSinking();
                    return;
                }
                // leever.s:@subid01_stateA consumes RNG even when a wall
                // immediately forces this update to sink.
                if (Record.SubId == 1 && _random.Next().Value < 0x14)
                    _angle = CardinalAngleToward(enemyTarget ?? linkPosition);
                if (HasWallOrHoleAhead())
                {
                    BeginSinking();
                    return;
                }

                Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position),
                    Behavior.ChaseSpeedRaw, _angle).PrecisePosition;
                AdvanceAnimation();
                QueueRedraw();
                return;

            case LeeverState.Sinking:
                if (AnimationParameter == 1)
                {
                    _state = LeeverState.Underground;
                    SetRandomUndergroundCounter();
                    Visible = false;
                    QueueRedraw();
                    return;
                }
                AdvanceAnimation();
                return;
        }
    }

    /// <summary>
    /// ENEMY_LEEVER state 0 consumes the common draw, then its counter draw.
    /// It installs state $08 and intentionally remains hidden while
    /// the destination room is preloaded. State-$08 timing stays frozen until
    /// scrolling completes.
    /// </summary>
    internal void PrepareForScreenTransition()
    {
        if (_state != LeeverState.Uninitialized)
            return;
        ConsumeNativeStandardInit(_random); // shared property load and state-zero var3d draw.
        _state = LeeverState.Underground;
        SetRandomUndergroundCounter();
    }

    private bool TryChooseSpawnPosition(
        Vector2 linkPosition,
        Vector2I linkFacing,
        int frameCounter,
        out Vector2 spawn)
    {
        if (Record.SubId == 1)
        {
            int candidate = _random.Next().Value & 0x77;
            spawn = new Vector2((candidate & 15) * 16 + 8, (candidate >> 4) * 16 + 8);
            return _room.GetTerrainInfo(spawn).Collision == 0;
        }
        int direction = linkFacing == Vector2I.Up ? 0
            : linkFacing == Vector2I.Right ? 1
            : linkFacing == Vector2I.Down ? 2
            : linkFacing == Vector2I.Left ? 3
            : 0;
        int offsetIndex = direction * 4 + (frameCounter & 0x03);
        int packed = unchecked((byte)(
            _room.GetPackedPosition(linkPosition) +
            Behavior.LinkRelativeOffsets[offsetIndex].Value));
        int tileY = packed >> 4;
        int tileX = packed & 0x0f;
        if (tileY >= 8 || tileX >= 10)
        {
            spawn = default;
            return false;
        }

        spawn = new Vector2(tileX * 16 + 8, tileY * 16 + 8);
        return _room.GetTerrainInfo(spawn).Collision == 0;
    }

    private int CardinalAngleToward(Vector2 linkPosition) =>
        (OracleObjectMovement.Shared.RelativeAngle(Position, linkPosition) +
            Behavior.CardinalRounding) & Behavior.CardinalMask;

    private bool HasWallOrHoleAhead() =>
        EnemyAdjacentWallResolver.Shared.ProbeTopDown(
            Position,
            _angle,
            point =>
                point.X < 0 || point.X >= _room.Width ||
                point.Y < 0 || point.Y >= _room.Height ||
                _room.IsSolidForEnemyMovement(point, holesAreWalls: true))
        .Bitset != 0;

    private void BeginSinking()
    {
        _state = LeeverState.Sinking;
        _collisionEnabled = false;
        RestartAnimation(2);
    }

    private void SetRandomUndergroundCounter()
    {
        int index = _random.Next().Value & 0x03;
        _counter = Behavior.UndergroundCounters[index].Value;
    }
}

internal enum LeeverState
{
    Uninitialized,
    Underground = 8,
    Emerging,
    Chasing,
    Sinking
}
