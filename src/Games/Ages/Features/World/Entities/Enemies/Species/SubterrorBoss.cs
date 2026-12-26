
namespace Oracles;

/// <summary>ENEMY_SUBTERROR $72 native Moonlit Grotto miniboss.</summary>
internal sealed partial class SubterrorBoss : EnemyCharacter
{
    internal override bool InitializationPending => !_initialized;

    private static readonly int[] UndergroundSpeeds = [0x14, 0x28, 0x3c];
    private static readonly int[] DrillAttackWaits = [120, 90, 60];
    private static readonly int[] AboveGroundDurations = [60, 90, 120, 180];

    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private Action<int> _playSound = null!;
    private Func<bool> _shuttersClosed = null!;
    private Action _disableLink = null!;
    private Action _enableLink = null!;
    private Action _restoreRoomMusic = null!;
    private Action<int, string, Vector2> _showDialogue = null!;
    private Func<bool> _dialogueOpen = null!;
    private Func<long> _animationTick = null!;
    private string _introMessage = string.Empty;
    private SubterrorState _state = SubterrorState.WaitingForDoors;
    private int _substate;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private int _speed;
    private int _zFixed;
    private int _speedZ;
    private int _dirtCounter;
    private bool _dirtEnabled;
    private bool _initialized;
    private Action _initializeBossRoom = null!;
    private bool _introActive = true;
    private bool _acceptedHit;
    private bool _shovelHitPending;
    private bool _dying;
    private int _deathCounter;
    private Vector2 _linkPosition;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal SubterrorState State => _state;
    internal int Substate => _substate;
    internal int Counter1 => _counter1;
    internal int Counter2 => _counter2;
    internal int Speed => _speed;
    internal int ZFixed => _zFixed;
    internal int NativeAngle => _angle;
    protected override int SwordInvincibilityFrames => 0x20; // ENEMYDMG_30
    internal int DirtCounter => _dirtCounter;
    internal bool IntroActive => _introActive;
    internal bool Defeated => _dying || IsDead;
    internal bool ShovelCollisionEnabled =>
        !_dying && _state == SubterrorState.UndergroundMoving &&
        _substate == 1;
    // The underground collision mode survives the drilling tell and the
    // first emergence arc. Those states can receive a hit but ignore it.
    internal bool ShovelCollisionModeActive => !_dying &&
        (_state == SubterrorState.UndergroundMoving ||
         _state == SubterrorState.Drilling && _substate == 0 && _counter2 != 0 ||
         _state == SubterrorState.AboveGround && _substate == 0 && _counter1 == 1);
    internal bool DrillingCollisionEnabled =>
        !_dying && _state == SubterrorState.Drilling &&
        _substate == 0 && _counter2 == 0;
    internal bool Vulnerable =>
        !_dying && _state == SubterrorState.AboveGround &&
        (_substate != 0 || _counter1 == 0);
    internal int NativeCollisionMode => ShovelCollisionModeActive ? EnemyCollisionMode.SubterrorUnderground :
        _state == SubterrorState.Drilling ? EnemyCollisionMode.SubterrorDrilling : EnemyCollisionMode.StandardMiniboss;
    internal override bool CollisionEnabled =>
        base.CollisionEnabled && (DrillingCollisionEnabled || Vulnerable);

    protected override Vector2 AnimationDrawOffset =>
        base.AnimationDrawOffset + Vector2.Down * (_zFixed / 256.0f);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int> playSound,
        Func<bool> shuttersClosed,
        Action disableLink,
        Action enableLink,
        Action restoreRoomMusic,
        Action<int, string, Vector2> showDialogue,
        Func<bool> dialogueOpen,
        Func<long> animationTick,
        string introMessage,
        Action initializeBossRoom)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _room = room;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _playSound = playSound;
        _shuttersClosed = shuttersClosed;
        _disableLink = disableLink;
        _enableLink = enableLink;
        _restoreRoomMusic = restoreRoomMusic;
        _showDialogue = showDialogue;
        _dialogueOpen = dialogueOpen;
        _animationTick = animationTick;
        _introMessage = introMessage;
        _initializeBossRoom = initializeBossRoom;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record));
        Name = "Subterror";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    private void InitializeState()
    {
        _initializeBossRoom();
        AssetRoot = AgesGameContent.AssetRoot;
        _speed = 0x3c;
        _angle = ObjectAngle.Down;
        _counter2 = 30;
        _dirtCounter = 7;
        _dirtEnabled = true;
    }

    internal void UpdateFrame(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead)
            return;
        if (!_initialized)
        {
            PrepareForScreenTransition();
            return;
        }
        _linkPosition = player.Position;
        bool shovelHit = _shovelHitPending;
        _shovelHitPending = false;
        BeginFrame();
        if (_dying)
        {
            Visible = (_deathCounter & 1) != 0;
            if (--_deathCounter == 0)
            {
                if (!TrySpawnNativePart(new BossDeathExplosionSpawn(Position, Record.Id), spawns))
                { _deathCounter = 1; return; }
                Finish();
                _restoreRoomMusic();
            }
            QueueRedraw();
            return;
        }

        if (_dirtEnabled)
        {
            _dirtCounter = DecrementByte(_dirtCounter);
            if (_dirtCounter == 0)
                SpawnDirt(spawns);
        }

        switch (_state)
        {
            case SubterrorState.WaitingForDoors:
                UpdateIntro(spawns);
                break;
            case SubterrorState.Digging:
                if (AdvanceTransitionAnimation())
                    BeginUndergroundMovement(spawns);
                break;
            case SubterrorState.UndergroundMoving:
                UpdateUnderground(player, spawns, shovelHit);
                break;
            case SubterrorState.Drilling:
                UpdateDrilling(spawns);
                break;
            case SubterrorState.AboveGround:
                UpdateAboveGround(spawns);
                break;
        }
        QueueRedraw();
    }

    internal void PrepareForScreenTransition()
    {
        if (_initialized)
            return;
        _random.Next(); // enemyStandardUpdate's state-zero initialization.
        _initialized = true;
        InitializeState();
        Visible = false;
        QueueRedraw();
    }

    internal bool TryApplyShovelHit(Rect2 hitbox, Vector2 sourcePosition)
    {
        _ = sourcePosition;
        if (!ShovelCollisionModeActive || _shovelHitPending ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox))
            return false;

        // collisionEffect1c publishes JUST_HIT with the shovel column. The
        // underground AI consumes that status on its next native visit.
        _shovelHitPending = true;
        DeferNativeHitStatus();
        return true;
    }

    private void BeginShovelEmergence()
    {
        _state = SubterrorState.AboveGround;
        _substate = 0;
        _dirtEnabled = false;
        _counter1 = 1;
        _speedZ = -0x100;
        _speed = 0x28;
        _angle = OracleObjectMovement.Shared.RelativeAngle(
            Position, _linkPosition) ^ ObjectAngle.HalfTurn;
        SetCollisionRadii(6, 6);
        Visible = true;
        SetAnimation(5);
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (!Vulnerable || _dying || !base.TakeSwordHit(sourcePosition, damage))
            return false;
        _acceptedHit = true;
        if (IsDead)
            BeginDeath();
        return true;
    }

    internal override bool TakeBurnHit(int damage)
    {
        if (!Vulnerable || _dying || !base.TakeBurnHit(damage))
            return false;
        _acceptedHit = true;
        if (IsDead)
            BeginDeath();
        return true;
    }

    private void UpdateIntro(ICollection<RoomEntitySpawn> spawns)
    {
        _disableLink();
        switch (_substate)
        {
            case 0:
                if (!_shuttersClosed())
                    return;
                _counter2 = DecrementCounter2(_counter2);
                if (_counter2 != 0)
                    return;
                MovePlanar();
                if (OracleObjectPosition.HighByte(Position.Y) < 0x58)
                    return;

                _playSound(SoundId.SndDig);
                Visible = true;
                _dirtEnabled = false;
                SetAnimation(6);
                SetCurrentTile(0x4c);
                _substate = 1;
                return;

            case 1:
                if (!AdvanceTransitionAnimation())
                    return;
                spawns.Add(new RockDebrisSpawn(Position, InteractionId.RockDebris));
                _substate = 2;
                _counter1 = 60;
                _zFixed = 0;
                _speedZ = -0x200;
                SetAnimation(5);
                return;

            case 2:
                if (!OracleObjectMath.UpdateSpeedZ(
                        ref _zFixed, ref _speedZ, 0x10))
                {
                    return;
                }
                SetAnimation(2);
                _counter1 = DecrementByte(_counter1);
                if (_counter1 != 0)
                    return;
                _showDialogue(0x2f03, _introMessage, Position);
                _substate = 3;
                return;

            case 3:
                if (_dialogueOpen())
                    return;
                _playSound(SoundId.MusMiniboss);
                _enableLink();
                _introActive = false;
                BeginDigging();
                return;
        }
    }

    private void BeginDigging()
    {
        _state = SubterrorState.Digging;
        // subterror_digIntoGround retains substate; state9 ignores it until
        // subterror_beginUndergroundMovement explicitly clears the byte.
        SetAnimation(4);
    }

    private void BeginUndergroundMovement(ICollection<RoomEntitySpawn> spawns)
    {
        _state = SubterrorState.UndergroundMoving;
        _substate = 0;
        _angle = 0xff;
        Visible = false;
        _counter1 = 60;
        _counter2 = DrillAttackWaits[AngerLevel()];
        _playSound(SoundId.SndDig);
        SpawnDirt(spawns);
    }

    private void UpdateUnderground(
        Player player,
        ICollection<RoomEntitySpawn> spawns, bool shovelHit)
    {
        if (_substate == 0)
        {
            _counter1 = DecrementByte(_counter1);
            if (_counter1 != 0)
                return;
            _substate = 1;
            ResetUndergroundMovement(player.Position, spawns);
            return;
        }
        if (_substate == 2)
        {
            _counter2 = DecrementCounter2(_counter2);
            _counter1 = DecrementByte(_counter1);
            if (_counter1 == 0)
            {
                _substate = 1;
                ResetUndergroundMovement(player.Position, spawns);
            }
            return;
        }

        if (shovelHit)
        {
            BeginShovelEmergence();
            return;
        }

        MovePlanar();
        if (TouchesWallOrHole())
        {
            _substate = 2;
            _counter1 = 90;
            Visible = false;
            _dirtEnabled = false;
            return;
        }

        _counter1 = DecrementByte(_counter1);
        if (_counter1 == 0)
            ResetUndergroundMovement(player.Position, spawns);
        _counter2 = DecrementCounter2(_counter2);
        // bank0.objectCheckLinkWithinDistance subtracts |dy| from C=$18,
        // then requires |dx| < the remainder. It compares high bytes only.
        if (_counter2 != 0 ||
            Math.Abs(OracleObjectPosition.HighByte(Position.X) - OracleObjectPosition.HighByte(player.Position.X)) +
            Math.Abs(OracleObjectPosition.HighByte(Position.Y) - OracleObjectPosition.HighByte(player.Position.Y)) >= 0x18)
        {
            return;
        }

        int packed = _room.GetPackedPosition(player.Position);
        // subterror_stateA writes yh/xh from Link's packed tile centre;
        // it leaves the pre-drill coordinate low bytes intact.
        Position = new Vector2(
            (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packed >> 4) * OracleRoomData.MetatileSize + 8) + (Position - Position.Floor());
        _state = SubterrorState.Drilling;
        _substate = 0;
        _dirtEnabled = false;
        _counter1 = 60;
        _counter2 = 30;
        SetCollisionRadii(6, 6);
        SetAnimation(6);
    }

    private void ResetUndergroundMovement(
        Vector2 linkPosition,
        ICollection<RoomEntitySpawn> spawns)
    {
        int target = OracleObjectMovement.Shared.RelativeAngle(
            Position, linkPosition);
        _angle = ((_angle ^ ObjectAngle.HalfTurn) == target)
            ? (target + 8) & 0x1f
            : target;
        _counter1 = 30;
        _speed = UndergroundSpeeds[AngerLevel()];
        SetCollisionRadii(10, 10);
        SpawnDirt(spawns);
    }

    private void UpdateDrilling(ICollection<RoomEntitySpawn> spawns)
    {
        if (_substate == 0)
        {
            if (_counter2 != 0)
            {
                _counter2 = DecrementByte(_counter2);
                if (_counter2 != 0)
                    return;
                Visible = true;
                _playSound(SoundId.SndShock);
            }
            AdvanceAnimation();
            _counter1 = DecrementByte(_counter1);
            if (_counter1 != 0)
                return;
            _counter1 = 60;
            SetAnimation(7);
            _substate = 1;
            return;
        }

        if (!AdvanceTransitionAnimation())
            return;
        BeginUndergroundMovement(spawns);
        _dirtEnabled = false;
    }

    private void UpdateAboveGround(ICollection<RoomEntitySpawn> spawns)
    {
        if (_substate == 0)
        {
            _movement.MoveAtAngle(_angle, _speed, allowHoles: true);
            if (!OracleObjectMath.UpdateSpeedZ(
                    ref _zFixed, ref _speedZ, 0x10))
            {
                return;
            }

            _acceptedHit = false;
            _counter1 = DecrementByte(_counter1);
            if (_counter1 == 0)
            {
                _speedZ = -0x80;
                return;
            }
            _counter1 = 180;
            _substate = 1;
            return;
        }

        if (_substate == 1)
        {
            if (!_acceptedHit)
            {
                AdvanceAnimation();
                _counter1 = DecrementByte(_counter1);
                if (_counter1 != 0)
                    return;
            }
            _acceptedHit = false;
            _substate = 2;
            _angle = _random.Next().Value & 0x1c;
            _speed = 0x14;
            _counter1 = AboveGroundDurations[_random.Next().Value & 0x03];
            SetAnimationFromAngle();
            return;
        }

        AdvanceAnimation();
        if (AnimationParameter != 0)
            _playSound(SoundId.SndLand);
        MoveAndBounce();
        _counter1 = DecrementByte(_counter1);
        if (_counter1 == 0)
            BeginDigging();
    }

    private void SpawnDirt(ICollection<RoomEntitySpawn> spawns)
    {
        _dirtCounter = 7;
        _dirtEnabled = true;
        spawns.Add(new SubterrorDirtSpawn(Position));
        SetCurrentTile(0xef);
    }

    private void SetCurrentTile(int tile) =>
        _room.SetPositionTileAndCollision(
            Position,
            checked((byte)tile),
            collision: null,
            _animationTick());

    private bool TouchesWallOrHole() =>
        EnemyAdjacentWallResolver.Shared.Probe(
            Position,
            _angle,
            IsWallOrHole).Bitset != 0;

    private bool IsWallOrHole(Vector2I point) =>
        point.X < 0 || point.X >= _room.Width ||
        point.Y < 0 || point.Y >= _room.Height ||
        _room.IsSolidForEnemyMovement(point, holesAreWalls: true);

    private void MoveAndBounce()
    {
        MovePlanar();
        EnemyAdjacentWallProbe walls =
            EnemyAdjacentWallResolver.Shared.Probe(
                Position,
                _angle,
                IsWallOrHole);
        if (walls.Bitset == 0)
            return;
        _angle = EnemyAdjacentWallResolver.Shared.BounceAngle(_angle, walls);
        SetAnimationFromAngle();
    }

    private void MovePlanar()
    {
        Vector2 precise = Position;
        ApplyMovementSpeed(ref precise, _speed, _angle);
        Position = precise;
    }

    private void SetAnimationFromAngle()
    {
        int direction = ((_angle << 1) & 0xff) >> 4;
        SetAnimation(direction & 0x03);
    }

    private int AngerLevel() =>
        Health >= 0x0a ? 0 : Health >= 0x06 ? 1 : 2;

    private void BeginDeath()
    {
        Revive(1);
        _dying = true;
        _deathCounter = 120;
        _dirtEnabled = false;
        _disableLink();
        _playSound(SoundId.SndBossDead);
    }

    private static int DecrementByte(int value) => (value - 1) & 0xff;
    private static int DecrementCounter2(int value) =>
        value == 0 ? 0 : value - 1;

    // subterror_retFromCallerIfAnimationUnfinished returns to its caller
    // only when the freshly advanced animation parameter is nonzero.
    private bool AdvanceTransitionAnimation()
    {
        AdvanceAnimation();
        return AnimationParameter != 0;
    }
}

internal enum SubterrorState
{
    WaitingForDoors = 8,
    Digging = 9,
    UndergroundMoving = 10,
    Drilling = 11,
    AboveGround = 12
}
