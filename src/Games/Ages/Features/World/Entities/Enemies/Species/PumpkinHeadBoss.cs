
namespace Oracles;

/// <summary>
/// ENEMY_PUMPKIN_HEAD $78: destructible body, timed grabbable head, fleeing
/// ghost with persistent health, sword/thrown-head damage, and body
/// regeneration at the landed head.
/// </summary>
internal sealed partial class PumpkinHeadBoss : TransitionOffsetNode2D
{
    private readonly Func<RoomEntitySpawn, bool> _tryCreatePart;

    private readonly EnemyAnimationPlayer _body;
    private readonly EnemyAnimationPlayer _ghost;
    private readonly EnemyAnimationPlayer _head;
    private readonly PumpkinHeadDrawLayer[] _drawLayers;

    internal int BodyDrawPriority => _state == BossState.Stomping
        ? ObjectDrawPriority.InFrontOfLinkZIndex : ObjectDrawPriority.FixedLowPriorityZIndex;
    internal int GhostDrawPriority => _state is BossState.HeadExposed or BossState.Dying
        ? ObjectDrawPriority.BehindLinkZIndex
        : _stompActive && _stompFollowersFalling && !_stompGhostLanded
            ? ObjectDrawPriority.InFrontOfLinkZIndex : ObjectDrawPriority.FixedLowPriorityZIndex;
    private int _headFollowingPriority = ObjectDrawPriority.BehindLinkZIndex;
    private float _headPriorityLinkY;
    internal int HeadDrawPriority => _headHeld || _headThrown
        ? ObjectDrawPriority.InFrontOfLinkZIndex
        : _state is BossState.HeadExposed or BossState.Regenerating or BossState.Dying
            ? ObjectDrawPriority.BehindLinkZIndex : _headFollowingPriority;
    private readonly OracleRoomData _room;
    private readonly OracleRuntimeState _memory;
    private readonly OracleRandom _random;
    private readonly Action<int> _playSound;
    private readonly Func<int> _cameraY;
    private readonly Action<int> _startScreenShake;
    private readonly Action _disableLinkCollisionsAndMenu;
    private readonly Action _restoreRoomMusic;
    private readonly BraceletGrabGeometry _grab = new(AgesGameContent.AssetRoot);
    private readonly int _bodyPalette;
    private readonly int _ghostPalette;
    private readonly int _headPalette;
    private BossState _state = BossState.WaitingForDoors;
    private Vector2 _precisePosition;
    private Vector2 _headPosition;
    private Vector2 _ghostPosition;
    private Vector2I _throwDirection;
    private int _bodyHealth = 8;
    private int _ghostHealth;
    private int _counter;
    private int _walkCounter;
    private int _angle = ObjectAngle.Down;
    private int _headAngle = 0xff;
    private int _invincibility;
    private NativeEnemyHitLatch _bodyHit, _ghostHit;
    private bool _ghostDeathStarted, _relatedDeathRequested, _bodyRetired, _headRetired;
    private int _ghostDeathCounter;
    private int _ghostExposedState, _headExposedState, _ghostLandingCounter;
    private int _headGrabSubstate, _headGrabFacing, _headGrabDirection;
    private int _ghostInvincibility;
    private bool _ghostDamageFlash;
    private int _headZ;
    private int _headSpeedZ;
    private int _ghostZ;
    private int _ghostSpeedZ;
    private bool _headHeld;
    private bool _headThrown;
    private int _stompTimer;
    private int _stompsRemaining;
    private int _bodyZFixed;
    private int _bodySpeedZ;
    private int _introHeadZFixed;
    private int _introHeadSpeedZ;
    private int _introGhostZFixed;
    private int _introGhostSpeedZ;
    private bool _bodyLanded;
    private int _frameCounter;
    private bool _projectileFired;
    private bool _initialized;
    private int _ghostIntroState, _headIntroState;
    private bool _bodyIntroStarted;
    private int _bodyRadiusX = 12;
    private bool _introGhostVisible = true;
    private ExposedPhase _exposedPhase;
    private RegenerationPhase _regenerationPhase;
    private bool _headGrabbable;
    private bool _ghostVisible;
    private bool _ghostTerrainEffects;
    private bool _regeneratingBodyVisible;
    private bool _headAirborne;
    private bool _ghostAirborne;
    private int _exposedHeadZFixed;
    private int _exposedGhostZFixed;
    private int _ghostAngle;
    private Vector2 _ghostTarget;
    private bool _stompActive;
    private bool _stompFollowersFalling;
    private bool _stompGhostVisible;
    private bool _stompGhostLanded;
    private bool _stompGhostFollowing;
    private bool _stompHeadLanded;
    private int _stompHeadZFixed;
    private int _stompHeadSpeedZ;
    private int _stompGhostZFixed;
    private int _stompGhostSpeedZ;
    private readonly EnemyBehaviorTables _behavior = EnemyBehaviorTables.For(AgesGameContent.AssetRoot);

    internal BossState State => _state;
    internal bool InitializationPending => !_initialized;
    internal bool IsDead => _state == BossState.Dead;
    internal bool IntroActive => _state is BossState.WaitingForDoors or BossState.Falling;
    internal bool HeadHeld => _headHeld;
    internal bool HeadThrown => _headThrown;
    internal Vector2I HeadThrowDirection => _throwDirection;
    internal Vector2 HeadPosition => _headPosition;
    internal Vector2 GhostPosition => _ghostPosition;
    internal int HeadZ => _headZ;
    internal int BodyZ => _bodyZFixed >> 8;
    internal bool BodyRetired => _bodyRetired;
    internal bool HeadRetired => _headRetired;
    internal bool ShadowOwnerExists => !_bodyRetired;
    internal bool GhostDeathStarted => _ghostDeathStarted;
    internal bool GhostHitPending => _ghostHit.Pending;
    internal int GhostDeathCounter => _ghostDeathCounter;
    internal bool GhostVisible => _ghostVisible;
    internal int BodyHealth => _bodyHealth;
    internal int GhostHealth => _ghostHealth;
    internal int Angle => _angle;
    internal int BodyPalette => _bodyPalette;
    internal int GhostPalette => _ghostPalette;
    internal int HeadPalette => _headPalette;
    internal int CollisionZ =>
        _state == BossState.HeadExposed ? _ghostZ : BodyZ;
    private bool BodyActive => _state is BossState.Active or
        BossState.PreparingStomp or BossState.Stomping or
        BossState.StompLanded or BossState.Firing;
    internal Rect2 CollisionBounds
    {
        get
        {
            Vector2 center = BodyActive ? Position : _ghostPosition;
            float radiusX = BodyActive ? _bodyRadiusX : 6;
            const float radiusY = 6;
            return new Rect2(
                center - new Vector2(radiusX, radiusY),
                new Vector2(radiusX * 2, radiusY * 2));
        }
    }

    internal PumpkinHeadBoss(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int> playSound,
        Func<int> cameraY,
        Action<int> startScreenShake,
        Action disableLinkCollisionsAndMenu,
        Action restoreRoomMusic,
        int bodyPalette,
        int ghostPalette,
        OracleRuntimeState memory,
        Func<RoomEntitySpawn, bool> tryCreatePart)
    {
        _tryCreatePart = tryCreatePart;
        AssetRoot = record.AssetRoot;
        _room = room;
        _memory = memory;
        _random = random;
        _playSound = playSound;
        _cameraY = cameraY;
        _startScreenShake = startScreenShake;
        _disableLinkCollisionsAndMenu = disableLinkCollisionsAndMenu;
        _restoreRoomMusic = restoreRoomMusic;
        _bodyPalette = bodyPalette;
        _ghostPalette = ghostPalette;
        _headPalette = record.Palette;
        _ghostHealth = record.Health;
        Position = position;
        _precisePosition = position;
        _headPosition = position;
        _ghostPosition = position;
        Name = "PumpkinHead";
        Image source = EnemyVisualSource.LoadComposite(record.Sprites, record.AssetRoot);
        _body = BuildAnimation(source, record, _bodyPalette, 0x0d);
        _ghost = BuildAnimation(source, record, _ghostPalette, 0x0a);
        _head = BuildAnimation(source, record, _headPalette, 0x04);
        _drawLayers = new PumpkinHeadDrawLayer[3];
        // source allocation order is body, ghost, head; reverse the painting
        // order for equal-priority cells. Each part has its own visible byte.
        for (int part = 2; part >= 0; part--)
        {
            _drawLayers[part] = new PumpkinHeadDrawLayer(this, part)
            {
                Name = part == 0 ? "Body" : part == 1 ? "Ghost" : "Head",
                ZAsRelative = false
            };
            AddChild(_drawLayers[part]);
        }
    }

    internal void PrepareForScreenTransition()
    {
        if (_initialized) return;
        _random.Next(); // enemyStandardUpdate initializes the native subid1 body.
        _initialized = true;
    }

    internal void UpdateFrame(
        Player player,
        ICollection<RoomEntitySpawn> spawns,
        int frameCounter,
        Vector2 linkTarget)
    {
        if (IsDead) return;
        if (_relatedDeathRequested)
        {
            _bodyRetired = true;
            return;
        }
        _frameCounter = frameCounter & 0xff;
        _headPriorityLinkY = player.NativeObjectPriorityY;
        if (_invincibility > 0)
            _invincibility--;
        if (_ghostInvincibility > 0)
            _ghostInvincibility--;
        if (!_initialized)
        {
            PrepareForScreenTransition();
            return;
        }
        // enemyCode78 runs its ordinary handler on JUST_HIT, even when
        // collision just reduced HP to zero. NO_HEALTH is the following visit.
        bool bodyHit = _bodyHit.Consume();
        if (!bodyHit && BodyActive && _bodyHealth == 0)
        {
            ExposeHead();
            spawns.Add(new PuzzlePuffSpawn(Position, SoundId.SndPoof));
            QueueRedraw();
            return;
        }
        switch (_state)
        {
            case BossState.WaitingForDoors:
                // The shared spawner has already admitted all three enemies.
                // A full PART pool delays only the body's state $08 visit.
                if (!_tryCreatePart(new BossShadowSpawn(this, () => BodyZ, () => ShadowOwnerExists, Size: 1, YOffset: 6))) break;
                _bodyIntroStarted = true;
                _bodyZFixed = OracleObjectMath.ZAboveScreen(Position, _cameraY(), 8);
                _state = BossState.Falling;
                break;
            case BossState.Falling:
                if (!_bodyLanded)
                {
                    if (OracleObjectMath.UpdateSpeedZ(ref _bodyZFixed, ref _bodySpeedZ, 0x10))
                    {
                        _bodyLanded = true;
                        _angle = ObjectAngle.Down;
                        _counter = 30;
                        _startScreenShake(30);
                        _playSound(SoundId.SndDoorClose);
                    }
                    break;
                }
                if (unchecked((byte)_headZ) < 0xf0 || --_counter != 0) break;
                _state = BossState.Active;
                _stompGhostZFixed = _introGhostZFixed;
                _stompHeadZFixed = _introHeadZFixed;
                _ghostZ = 0;
                ChooseStompSchedule();
                ChooseWalk();
                UpdateFollowingHead();
                break;
            case BossState.Active:
                if ((_frameCounter & 1) == 0)
                {
                    _stompTimer = Math.Max(0, _stompTimer - 1);
                    if (_stompTimer == 0)
                    {
                        _state = BossState.PreparingStomp;
                        _counter = 60;
                        // countdownUntilStomp falls through the following
                        // schedule routine before returning to state0b.
                        ChooseStompSchedule();
                        UpdateFollowingHead();
                        break;
                    }
                }
                // pumpkinHead_body_state0b chooses its next action before
                // motion on counter expiry, or after a blocked terrain step.
                _walkCounter = (_walkCounter - 1) & 0xff;
                if (_walkCounter == 0 || !MoveAlongTerrain(ref _precisePosition, 0x14, _angle))
                    ChooseWalkOrFire(linkTarget);
                else
                    _body.Advance();
                Position = _precisePosition.Floor();
                _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
                UpdateFollowingHead();
                break;
            case BossState.PreparingStomp:
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                    BeginStomp(linkTarget);
                else
                {
                    if ((_counter & 1) != 0)
                        FaceCardinalToward(linkTarget);
                    UpdateFollowingHead();
                }
                break;
            case BossState.Stomping:
                bool bodyLanded = OracleObjectMath.UpdateSpeedZ(
                    ref _bodyZFixed, ref _bodySpeedZ, 0x30);
                // state0e applies terrain velocity only while airborne;
                // its landing visit leaves planar words and scratch alone.
                if (!bodyLanded)
                    MoveAlongTerrain(ref _precisePosition, 0x28, _angle);
                Position = _precisePosition.Floor();
                UpdateStompFollowers();
                if (bodyLanded)
                {
                    _counter = _stompsRemaining == 1 ? 30 : 15;
                    _state = BossState.StompLanded;
                    _startScreenShake(20);
                    _playSound(SoundId.SndDoorClose);
                }
                break;
            case BossState.StompLanded:
                UpdateStompFollowers();
                if (--_counter != 0)
                    break;
                _stompsRemaining--;
                if (_stompsRemaining > 0)
                    BeginStomp(linkTarget);
                else
                {
                    _state = BossState.Active;
                    ChooseWalk();
                }
                break;
            case BossState.Firing:
                // source body wait56 and head wait20 expire together at
                // remaining36; this visit decrements the shared proxy after fire.
                // head state0c/state0d update priority on non-fire
                // visits; the fire visit itself retains the previous byte.
                if (_counter != 37) UpdateHeadRelativePriority();
                if (!_projectileFired && _counter == 37)
                {
                    _projectileFired = true;
                    bool admitted = _tryCreatePart(new PumpkinHeadProjectileSpawn(
                        _headPosition.Floor(), _angle, ZHigh: _headZ));
                    _head.SetAnimation((_angle >> 2) & 6);
                    if (admitted) _playSound(SoundId.SndVeranFairyAttack);
                }
                if (--_counter == 0)
                {
                    _state = BossState.Active;
                    ChooseWalk();
                }
                break;
            case BossState.HeadExposed:
                if ((_ghostHealth != 0 || _ghostHit.Pending) &&
                    _exposedPhase is not (ExposedPhase.LaunchInit or ExposedPhase.Airborne) && UpdateExposedGhost(linkTarget))
                    _ghost.Advance();
                if (!_headHeld && !_headThrown && _exposedPhase is not (ExposedPhase.LaunchInit or ExposedPhase.Airborne or ExposedPhase.Grabbable))
                    _head.Advance();
                break;
            case BossState.Regenerating:
                UpdateRegeneration(spawns);
                break;
            case BossState.Dying:
                // The physical ghost slot owns enemyBoss_dead.
                break;
        }
        QueueRedraw();
    }

    internal int IntroState(int subId) => subId switch
    {
        1 => !_initialized ? 0 : !_bodyIntroStarted ? 8 : _bodyLanded ? 10 : 9,
        2 => _ghostIntroState,
        3 => _headIntroState,
        _ => throw new ArgumentOutOfRangeException(nameof(subId))
    };

    internal void UpdateFollowerIntro(int subId)
    {
        ref int state = ref (subId == 2 ? ref _ghostIntroState : ref _headIntroState);
        if (state == 0)
        {
            _random.Next();
            state = 8;
            return;
        }
        if (!IntroActive) return;
        bool ghost = subId == 2;
        ref int z = ref (ghost ? ref _introGhostZFixed : ref _introHeadZFixed);
        ref int speed = ref (ghost ? ref _introGhostSpeedZ : ref _introHeadSpeedZ);
        ref int height = ref (ghost ? ref _ghostZ : ref _headZ);
        switch (state)
        {
            case 8:
                z = OracleObjectMath.ZAboveScreen(ghost ? _ghostPosition : _headPosition, _cameraY(), ghost ? 0x20 : 0x30);
                height = z >> 8;
                state = 9;
                if (!ghost) _headFollowingPriority = ObjectDrawPriority.BehindLinkZIndex;
                break;
            case 9:
                OracleObjectMath.UpdateSpeedZ(ref z, ref speed, 0x10);
                height = z >> 8;
                if (height < -16) break;
                height = -16;
                z = (-16 << 8) | (z & 0xff);
                state = 10;
                if (!ghost)
                {
                    _memory.SetField("wActiveMusic", (byte)SoundId.MusBoss);
                    _playSound(SoundId.MusBoss);
                }
                break;
            case 10:
                if (ghost)
                {
                    if (_headZ != -16) break;
                    state = 11;
                    _introGhostVisible = false;
                    _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
                    _ghostZ = BodyZ;
                    _introGhostZFixed = (_ghostZ << 8) | (_introGhostZFixed & 0xff);
                }
                else
                {
                    UpdateFollowingHead();
                }
                break;
            case 11 when ghost:
                _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
                _ghostZ = BodyZ;
                _introGhostZFixed = (_ghostZ << 8) | (_introGhostZFixed & 0xff);
                break;
        }
        QueueRedraw();
    }

    internal Vector2 NativeChildPosition(int subId) => subId switch
    {
        1 => _precisePosition,
        2 => _ghostPosition,
        3 => _headPosition,
        _ => throw new ArgumentOutOfRangeException(nameof(subId))
    };
    internal bool IntroChildVisible(int subId) => subId switch
    {
        1 => _bodyIntroStarted,
        2 => _ghostIntroState >= 9 && _introGhostVisible,
        3 => _headIntroState >= 9,
        _ => false
    };
    internal int IntroBodyCounter => _counter;

    internal int IntroZFixed(int subId) => subId switch
    {
        1 => _bodyZFixed,
        2 => _introGhostZFixed,
        3 => _headIntroState < 10 ? _introHeadZFixed : (_headZ << 8) | (_introHeadZFixed & 0xff),
        _ => 0
    };

    // Each of the three native slots has a separate sprite presentation.
    // The body and ghost have explicit source priority writes, while
    // the following head updates its relative priority in its own handler.
    internal bool NativeBodyDrawn => IntroActive ? _bodyIntroStarted :
        _state is BossState.Active or BossState.PreparingStomp or BossState.Stomping or
            BossState.StompLanded or BossState.Firing || _state == BossState.Regenerating && _regeneratingBodyVisible;
    internal bool NativeGhostDrawn => IntroActive ? IntroChildVisible(2) :
        _state is BossState.Active or BossState.PreparingStomp or BossState.Stomping or
            BossState.StompLanded or BossState.Firing ? _stompGhostVisible :
        _state is BossState.HeadExposed or BossState.Dying && _ghostVisible;
    internal bool NativeHeadDrawn => IntroActive ? IntroChildVisible(3) : !_headRetired;
    internal int? NativeExplicitDrawFlags(int subId)
    {
        if (IntroActive)
        {
            if (IntroState(subId) < 9) return 0;
            if (subId == 1) return 0x83;
            if (subId == 2) return NativeGhostDrawn ? 0x83 : 3;
            if (subId == 3) return 0x80 | ObjectDrawPriority.ToVisibleBucket(_headFollowingPriority);
            return null;
        }
        if (subId == 1 && NativeBodyDrawn)
            return 0x80 | ObjectDrawPriority.ToVisibleBucket(BodyDrawPriority);
        if (subId == 2 && _state is BossState.Active or BossState.PreparingStomp or
            BossState.Stomping or BossState.StompLanded or BossState.Firing)
            return NativeGhostDrawn ? 0x80 | ObjectDrawPriority.ToVisibleBucket(GhostDrawPriority) : null;
        // The airborne head's state10 visit writes c2 and neither
        // falling state11 nor grounded state12 changes its draw byte.
        // State02's grab and throw have additional independent writers.
        if (subId == 3 && _state == BossState.Dying && !_headRetired && _headExposedState == 0x16)
            // The first ghost death visit starts its flicker but does not
            // kill the grounded head until the following related-object pass.
            return 0xc0 | ObjectDrawPriority.ToVisibleBucket(HeadDrawPriority);
        if (subId == 3 && _state == BossState.HeadExposed &&
            (_headExposedState is 0x11 or 0x12 or 0x16 && !_headHeld && !_headThrown ||
             _headExposedState == 2 && _headGrabSubstate >= 1))
            // @justGrabbed writes c1, @beingHeld/@released retain it,
            // and @atRest changes state to 16 and writes c2.
            return 0xc0 | ObjectDrawPriority.ToVisibleBucket(HeadDrawPriority);
        // The ghost's state13 enables terrain effects; state14's
        // counter-zero visit explicitly switches to the plain 82 priority.
        if (subId == 2 && (_state == BossState.HeadExposed && NativeGhostDrawn ||
            _state == BossState.Dying))
            // enemyBoss_dead flickers bit7 only; the last source priority
            // and terrain-effect bits remain live throughout death.
            return (_ghostVisible ? 0x80 : 0) | (_ghostTerrainEffects ? 0x40 : 0) |
                ObjectDrawPriority.ToVisibleBucket(GhostDrawPriority);
        if (subId == 3 && _state is BossState.Active or BossState.PreparingStomp or
            BossState.Stomping or BossState.StompLanded or BossState.Firing)
            return 0x80 | ObjectDrawPriority.ToVisibleBucket(_headFollowingPriority);
        return null;
    }
    internal int? NativePartRenderOamFlags(int subId)
    {
        // Body/ghost explicitly replace both source flag registers at state08.
        // Head retains the imported graphics descriptor and actual texture.
        if (subId == 1 && NativeBodyDrawn)
            return _invincibility > 0 && (_frameCounter & 4) == 0 ? _body.DamagePalette : _body.BasePalette;
        if (subId == 2 && NativeGhostDrawn)
            return _state is BossState.Dying or BossState.HeadExposed && _ghostDamageFlash && _ghostInvincibility > 0 && (_frameCounter & 4) == 0
                ? _ghost.DamagePalette : _ghost.BasePalette;
        if (subId == 3 && NativeHeadDrawn && EnemyDefinitionDatabase.For(AssetRoot).NativeOamFlags(0x78,3) is byte flags)
            return (flags & 0xf8) | _head.BasePalette;
        return null;
    }

    internal int BodyAnimationCounter => _body.RemainingUpdates;
    internal int BodyAnimationParameter => _body.CurrentParameter;
    internal int FollowerAnimationCounter(int subId) => (subId == 2 ? _ghost : _head).RemainingUpdates;
    internal int FollowerAnimationParameter(int subId) => (subId == 2 ? _ghost : _head).CurrentParameter;
    internal int HeadNativeAngle => _headAngle;
    internal int NativeExposedState(int subId) => subId == 2 ? _ghostExposedState : _headExposedState;
    internal int NativeExposedZFixed(int subId) => subId == 2 ? _exposedGhostZFixed : _exposedHeadZFixed;
    internal bool ExposedLaunchActive => _state == BossState.HeadExposed &&
        _exposedPhase is ExposedPhase.LaunchInit or ExposedPhase.Airborne or ExposedPhase.Grabbable;
    internal int FollowerNormalZFixed(int subId) => subId == 2 ?
        (_ghostZ << 8) | (_stompGhostZFixed & 0xff) : (_headZ << 8) | (_stompHeadZFixed & 0xff);

    internal bool BodyHitPending => _bodyHit.Pending;
    internal int BodyInvincibility => _invincibility;
    internal int BodyNativeCounter => _state == BossState.Active ? _walkCounter : _counter;
    internal int BodyNativeState => _state switch
    {
        BossState.WaitingForDoors or BossState.Falling => IntroState(1),
        BossState.Active => 0x0b, BossState.Firing => 0x0c,
        BossState.PreparingStomp => 0x0d, BossState.Stomping => 0x0e,
        BossState.StompLanded => 0x0f, BossState.HeadExposed or BossState.Dying => 0x10,
        _ => -1
    };
    internal Rect2 HeadCollisionBounds
    {
        get
        {
            int radiusX = (_head.AnimationIndex & 2) != 0 ? 6 : 8;
            return new Rect2(_headPosition - new Vector2(radiusX, 6), new Vector2(radiusX * 2, 12));
        }
    }

    internal void UpdateFollower(int subId, RoomEntityFrame frame, Action publishGrabbable, ICollection<RoomEntitySpawn> spawns)
    {
        if (IntroActive)
        {
            _headPriorityLinkY = frame.Player.NativeObjectPriorityY;
            UpdateFollowerIntro(subId);
            return;
        }
        if (subId == 2)
        {
            // JUST_HIT has one normal handler visit before NO_HEALTH.
            bool ghostHit = _ghostHit.Consume();
            if (_ghostHealth == 0 && !ghostHit && _state is BossState.HeadExposed or BossState.Dying)
            {
                AdvanceGhostDeath(frame.Counter);
                return;
            }
        }
        if (subId == 3 && _relatedDeathRequested)
        {
            if (!_headRetired)
            {
                _headRetired = true;
                _headHeld = _headThrown = false;
                spawns.Add(new PuzzlePuffSpawn(_headPosition.Floor(), SoundId.SndPoof, ZHigh: _headZ));
                QueueRedraw();
            }
            return;
        }
        if (_state != BossState.HeadExposed) return;
        if (subId == 2)
        {
            switch (_ghostExposedState)
            {
                case 0x0f:
                    _ghostSpeedZ = -0x120; _ghostAirborne = true; _ghostExposedState = 0x10;
                    break;
                case 0x10:
                    _ghostAirborne = !OracleObjectMath.UpdateSpeedZ(ref _exposedGhostZFixed, ref _ghostSpeedZ, 0x28);
                    _ghostZ = _exposedGhostZFixed >> 8;
                    if (!_ghostAirborne) { _ghostExposedState = 0x11; _ghostLandingCounter = 8; }
                    break;
                case 0x11:
                    if (--_ghostLandingCounter == 0) _ghostExposedState = 0x12;
                    break;
            }
        }
        else if (subId == 3)
        {
            switch (_headExposedState)
            {
                case 0x10:
                    _headSpeedZ = -0x120; _headAirborne = true; _headExposedState = 0x11;
                    _exposedPhase = ExposedPhase.Airborne;
                    break;
                case 0x11:
                    _headAirborne = !OracleObjectMath.UpdateSpeedZ(ref _exposedHeadZFixed, ref _headSpeedZ, 0x20);
                    _headZ = _exposedHeadZFixed >> 8;
                    if (!_headAirborne)
                    {
                        _headZ = 0; _headExposedState = 0x12; _headGrabbable = true;
                        _counter = 120; _exposedPhase = ExposedPhase.Grabbable;
                    }
                    break;
                case 0x12:
                    if (--_counter == 0) { BeginRegeneration(); break; }
                    goto case 0x16;
                case 2:
                    switch (_headGrabSubstate)
                    {
                        case 0:
                            _headGrabSubstate = 1;
                            _headGrabFacing = CarriedObjectMotion.DirectionIndex(frame.Player.FacingVector);
                            _headGrabDirection = _head.AnimationIndex;
                            if (_ghostExposedState < 0x13)
                            {
                                _ghostZ = -8;
                                _exposedGhostZFixed = (_ghostZ << 8) | (_exposedGhostZFixed & 255);
                                _ghostInvincibility = 12;
                                // The original writes signed $f4 (protection without palette flashing).
                                _ghostDamageFlash = false;
                            }
                            _ghostExposedState = 0x13;
                            _exposedPhase = ExposedPhase.GhostFleeInit;
                            break;
                        case 1:
                            int facing = CarriedObjectMotion.DirectionIndex(frame.Player.FacingVector);
                            if (facing != _headGrabFacing)
                            {
                                _headGrabFacing = facing;
                                _head.SetAnimation(((_headGrabDirection + facing) & 3) * 2);
                            }
                            break;
                        case 3:
                            _headThrown = false;
                            _headGrabbable = true;
                            _headExposedState = 0x16;
                            _ghostExposedState = 0x15;
                            _exposedPhase = ExposedPhase.GhostWaitInit;
                            break;
                    }
                    break;
                case 0x16:
                    if (_headGrabbable && _ghostHealth != 0)
                    {
                        publishGrabbable();
                        frame.Player.ApplyObjectPushOnOverlap(_headPosition, HeadCollisionBounds, frame.LinkTarget);
                    }
                    break;
            }
        }
        QueueRedraw();
    }

    internal bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        ICollection<RoomEntitySpawn>? spawns = null) =>
        GhostTargetActive ? ApplyGhostHit(hitbox, damage) : ApplyBodySwordHit(hitbox, damage);

    internal bool GhostTargetActive => _state == BossState.HeadExposed && _ghostVisible;
    internal bool BodyTargetActive => BodyActive && !_bodyHit.Pending && _bodyHealth > 0 && _invincibility == 0;
    internal bool GhostWeaponTargetActive => GhostTargetActive && _ghostHealth > 0 && _ghostInvincibility == 0;
    internal bool ApplyBodySwordHit(Rect2 hitbox, int damage)
    {
        if (!BodyTargetActive || !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox)) return false;
        _bodyHealth = Math.Max(0, _bodyHealth - Math.Max(1, damage));
        _invincibility = 0x20;
        _bodyHit.Publish();
        _playSound(SoundId.SndBossDamage);
        return true;
    }

    internal bool ApplyGhostSwordHit(Rect2 hitbox, int damage) => GhostWeaponTargetActive && ApplyGhostHit(hitbox, damage);
    internal void PublishBodyDeflection() => _bodyHit.Publish();

    internal void HandleLinkContact(Player player, int damage)
    {
        if (_state is not (BossState.Active or BossState.PreparingStomp or
            BossState.Stomping or BossState.StompLanded or BossState.Firing or
            BossState.HeadExposed))
            return;
        if (_state == BossState.HeadExposed && !_ghostVisible)
            return;
        Vector2 center = _state == BossState.HeadExposed ? _ghostPosition : Position;
        float radiusX = _state == BossState.HeadExposed ? 6 : _bodyRadiusX;
        if (player.OverlapsEnemyCollision(new Rect2(
                center - new Vector2(radiusX, 6), new Vector2(radiusX * 2, 12))))
        {
            player.ApplyEnemyContactDamage(center, damage);
        }
    }

    internal bool TryBeginHeadGrab(Player player)
    {
        if (_state != BossState.HeadExposed || !_headGrabbable || _headThrown ||
            player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            !_grab.Overlaps(new(player.EnemyContactPosition - new Vector2(6, 6), new(12, 12)),
                player.EnemyContactZ, CarriedObjectMotion.DirectionIndex(player.FacingVector), HeadCollisionBounds, _headZ, false))
            return false;
        _headHeld = true;
        _headGrabbable = false;
        _headExposedState = 2;
        _headGrabSubstate = 0;
        player.BeginCarriedObjectPose();
        return true;
    }

    internal int HeadZFixed => (_headZ << 8) | (_exposedHeadZFixed & 255);

    internal void CopyHeadHigh(Vector2 position, int z)
    {
        _headPosition = CopyPositionHigh(position, _headPosition);
        _headZ = z;
        _exposedHeadZFixed = HeadZFixed;
    }

    internal void ReleaseNativeHead(int angle)
    {
        _headHeld = false;
        _headThrown = true;
        _headGrabbable = false;
        _headGrabSubstate = 2;
        _throwDirection = angle switch
        {
            0 => Vector2I.Up, 8 => Vector2I.Right, 16 => Vector2I.Down, 24 => Vector2I.Left,
            _ => Vector2I.Zero
        };
    }

    internal void FinishNativeHeadBounce() => _headGrabSubstate = 3;

    internal OracleObjectPosition ApplyNativeHeadMovement(OracleObjectPosition position, int speed, int angle)
    {
        var velocity = NativeObjectMovement.Velocity(_memory, speed, angle);
        return position.Add(velocity.YFixed, velocity.XFixed);
    }

    public override void _Draw()
    {
        _drawLayers[0].ZIndex = BodyDrawPriority;
        _drawLayers[1].ZIndex = GhostDrawPriority;
        _drawLayers[2].ZIndex = HeadDrawPriority;
        foreach (var layer in _drawLayers) layer.QueueRedraw();
    }

    internal void DrawPart(Node2D canvas, int part)
    {
        Vector2 offset = TransitionDrawOffset;
        if (IntroActive)
        {
            if (part == 0 && _bodyIntroStarted)
                canvas.DrawTexture(_body.CurrentTexture, new Vector2(-16, -16 + BodyZ) + offset);
            else if (part == 1 && _ghostIntroState >= 9 && _introGhostVisible)
                canvas.DrawTexture(_ghost.CurrentTexture, _ghostPosition - Position + new Vector2(-16, -16 + _ghostZ) + offset);
            else if (part == 2 && _headIntroState >= 9)
                canvas.DrawTexture(_head.CurrentTexture, _headPosition - Position + new Vector2(-16, -16 + _headZ) + offset);
            return;
        }
        if (_state is BossState.Active or
            BossState.PreparingStomp or BossState.Stomping or
            BossState.StompLanded or BossState.Firing)
        {
            int bodyZ = _bodyZFixed >> 8;
            if (part == 0) canvas.DrawTexture(
                _invincibility > 0 && (_frameCounter & 4) == 0
                    ? _body.DamageTexture
                    : _body.CurrentTexture,
                new Vector2(-16, -16 + bodyZ) + offset);
            if (part == 1 && _stompGhostVisible)
            {
                canvas.DrawTexture(_ghost.CurrentTexture,
                    _ghostPosition - Position +
                    new Vector2(-16, -16 + _ghostZ) + offset);
            }
            int headDrawZ = _stompActive ? _headZ : _headZ + bodyZ;
            if (part == 2) canvas.DrawTexture(_head.CurrentTexture,
                _headPosition - Position + new Vector2(
                    -16, -16 + headDrawZ) + offset);
            return;
        }
        if (_state is BossState.HeadExposed or BossState.Regenerating or
            BossState.Dying)
        {
            if (part == 1 && (_state is BossState.Dying or BossState.HeadExposed) && _ghostVisible)
            {
                canvas.DrawTexture(
                    _ghostDamageFlash && _ghostInvincibility > 0 && (_frameCounter & 4) == 0
                        ? _ghost.DamageTexture
                        : _ghost.CurrentTexture,
                    _ghostPosition - Position + new Vector2(-16, -16 + _ghostZ) + offset);
            }
            if (_state is BossState.HeadExposed or BossState.Regenerating)
            {
                if (_state != BossState.Regenerating || _regeneratingBodyVisible)
                {
                    if (part == 0 && _state == BossState.Regenerating && _regeneratingBodyVisible)
                    {
                        canvas.DrawTexture(_body.CurrentTexture,
                            new Vector2(-16, -16) + offset);
                    }
                }
                if (part == 2) canvas.DrawTexture(_head.CurrentTexture,
                    _headPosition - Position + new Vector2(-16, -16 + _headZ) + offset);
            }
            else if (part == 2 && !_headRetired) canvas.DrawTexture(_head.CurrentTexture,
                _headPosition - Position + new Vector2(-16, -16 + _headZ) + offset);
        }
    }

    private void ExposeHead()
    {
        _state = BossState.HeadExposed;
        _bodyHealth = 8;
        _bodyZFixed &= 0xff;
        _ghostSpeedZ = 0;
        _exposedHeadZFixed = (_headZ << 8) | (_stompHeadZFixed & 0xff);
        _exposedGhostZFixed = (_ghostZ << 8) | (_stompGhostZFixed & 0xff);
        _ghostExposedState = 0x0f;
        _headExposedState = 0x10;
        _headGrabSubstate = 0;
        _headHeld = false;
        _headThrown = false;
        _headGrabbable = false;
        _ghostVisible = false;
        _exposedPhase = ExposedPhase.LaunchInit;
    }

    private bool UpdateExposedGhost(Vector2 linkTarget)
    {
        switch (_exposedPhase)
        {
            case ExposedPhase.GhostFleeInit:
                _ghostVisible = true;
                _ghostTerrainEffects = true; // ghost state13 objectSetVisiblec2.
                _ghostExposedState = 0x14;
                _counter = 60;
                _ghostSpeedZ = 0;
                // the source away helper XORs the full angle despite its
                // "Cardinal" name, and aims from the ghost's own position.
                _ghostAngle = OracleObjectMovement.Shared.RelativeAngle(_ghostPosition, linkTarget) ^ ObjectAngle.HalfTurn;
                _exposedPhase = ExposedPhase.GhostFlee;
                _ghost.SetAnimation(0x0a);
                return false;

            case ExposedPhase.GhostFlee:
            case ExposedPhase.GhostRoam:
                if (!OracleObjectMath.UpdateSpeedZ(
                    ref _exposedGhostZFixed, ref _ghostSpeedZ, 0x20))
                {
                    _ghostZ = _exposedGhostZFixed >> 8;
                    return false;
                }
                _ghostZ = 0;
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                {
                    _exposedPhase = ExposedPhase.GhostWaitInit;
                    _ghostTerrainEffects = false; // state14 counter-zero writes visible82.
                }
                // A head landing can select state15 before the countdown
                // reaches zero; that write does not touch the ghost draw byte.
                // State14 still moves and animates on the expiry visit.
                MoveGhost(_ghostAngle);
                return true;

            case ExposedPhase.GhostWaitInit:
                _counter = 120;
                _exposedPhase = ExposedPhase.GhostWait;
                _ghost.SetAnimation(9);
                return false;

            case ExposedPhase.GhostWait:
                // counter expiry takes precedence over checking head state02.
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                {
                    _counter = 60;
                    _ghostAngle = _random.Next().Value & 0x1c;
                    _exposedPhase = ExposedPhase.GhostRoam;
                    _ghost.SetAnimation(0x0a);
                    return false;
                }
                if (_headHeld || _headThrown)
                    return true;
                _ghostTarget = _headPosition.Floor();
                _exposedPhase = ExposedPhase.GhostSeek;
                _ghost.SetAnimation(0x0a);
                return false;

            case ExposedPhase.GhostSeek:
                // state17 compares modular HIGH bytes, before objectApplySpeed.
                if ((((int)_ghostPosition.X - (int)_ghostTarget.X + 8) & 255) < 17 &&
                    (((int)_ghostPosition.Y - (int)_ghostTarget.Y + 8) & 255) < 17)
                {
                    // State02 includes both held and released/thrown head.
                    if (!_headHeld && !_headThrown)
                        BeginRegeneration();
                    return false; // arrival never calls enemyAnimate.
                }
                _ghostAngle = OracleObjectMovement.Shared.RelativeAngle(
                    _ghostPosition, _ghostTarget);
                // pumpkinHead_ghost_state17 uses ecom_moveTowardPosition,
                // which calls objectApplySpeed directly. Its return to the
                // head is not constrained by the fleeing phase's terrain.
                _ghostPosition = NativeObjectMovement.ApplySpeed(_memory,
                    OracleObjectPosition.FromPixels(_ghostPosition), 0x32, _ghostAngle).PrecisePosition;
                return true;
        }
        return true;
    }

    private void MoveGhost(int angle)
    {
        MoveAlongTerrain(ref _ghostPosition, 0x32, angle);
    }

    private void BeginRegeneration()
    {
        _headHeld = false;
        _headThrown = false;
        _headGrabbable = false;
        _ghostVisible = false;
        _regeneratingBodyVisible = false;
        _state = BossState.Regenerating;
        _regenerationPhase = RegenerationPhase.Delay;
        _counter = 16;
        _head.SetAnimation(8);
    }

    private void UpdateRegeneration(ICollection<RoomEntitySpawn> spawns)
    {
        // the ghost remains in state0b while hidden, and copies the body
        // before the later head slot advances the regeneration sequence.
        _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
        _ghostZ = BodyZ;
        switch (_regenerationPhase)
        {
            case RegenerationPhase.Delay:
                if (--_counter != 0)
                    return;
                _headSpeedZ = -0x200;
                _exposedHeadZFixed = _headZ << 8;
                _head.SetAnimation(4);
                _regenerationPhase = RegenerationPhase.Rising;
                return;

            case RegenerationPhase.Rising:
                OracleObjectMath.UpdateSpeedZ(
                    ref _exposedHeadZFixed, ref _headSpeedZ, 0x20);
                _headZ = _exposedHeadZFixed >> 8;
                if (_headZ >= -15)
                    return;
                _headZ = -16;
                _headFollowingPriority = ObjectDrawPriority.BehindLinkZIndex; // regenerated head's source visible82.
                // objectCopyPosition copies the active head's X/Y/Z into the
                // related body. The following source write resets the body's
                // Z only, so the regenerated body belongs at the head.
                Position = _headPosition;
                _precisePosition = Position;
                _bodyZFixed = 0;
                _regenerationPhase = RegenerationPhase.BodyPuff;
                return;

            case RegenerationPhase.BodyPuff:
                spawns.Add(new PuzzlePuffSpawn(
                    Position, SoundId.SndPoof));
                _counter = 8;
                _regenerationPhase = RegenerationPhase.BodyAppearDelay;
                return;

            case RegenerationPhase.BodyAppearDelay:
                if (--_counter != 0)
                    return;
                _regeneratingBodyVisible = true;
                _counter = 30;
                _body.SetAnimation(0x0d);
                _regenerationPhase = RegenerationPhase.BodyResumeDelay;
                return;

            case RegenerationPhase.BodyResumeDelay:
                if (--_counter != 0)
                    return;
                _regeneratingBodyVisible = false;
                _state = BossState.Active;
                ChooseStompSchedule();
                ChooseWalk();
                return;
        }
    }

    private void ChooseWalk()
    {
        byte durationRandom = _random.Next().Value;
        _walkCounter = _behavior.PumpkinHeadWalkDurations[
            durationRandom & 0x0f].Value;
        _angle = _random.NextCardinalAngle();
        UpdateFacingAnimations();
    }

    private void ChooseWalkOrFire(Vector2 target)
    {
        int targetAngle = CardinalAngleToward(target);
        if (_angle == targetAngle && _random.Next().Value >= 0x40)
        {
            _state = BossState.Firing;
            _counter = 56;
            _projectileFired = false;
            _body.SetAnimation(0x0b + (_angle >> 3));
            _head.SetAnimation(((_angle >> 2) & 6) + 1);
            return;
        }
        ChooseWalk();
    }

    private void ChooseStompSchedule()
    {
        OracleRandomResult result = _random.Next();
        _stompTimer =
            _behavior.PumpkinHeadStompTimers[result.High & 0x07].Value;
        _stompsRemaining = 2 + (result.Low & 0x01);
    }

    private bool MoveAlongTerrain(ref Vector2 position, int speed, int angle)
    {
        var walls = EnemyAdjacentWallResolver.Shared.Probe(position, angle,
            point => point.X < 0 || point.Y < 0 || point.X >= _room.Width || point.Y >= _room.Height ||
                _room.IsSolidForEnemyMovement(point, holesAreWalls: true));
        return EnemyTerrainMovement.ApplyGivenAdjacentWalls(ref position, angle,
            NativeObjectMovement.Velocity(_memory, speed, angle), walls, speed);
    }

    private void BeginStomp(Vector2 target)
    {
        _state = BossState.Stomping;
        _bodyZFixed = 0;
        _bodySpeedZ = -0x3a0;
        _stompActive = true;
        _stompFollowersFalling = false;
        _stompGhostVisible = false;
        _stompGhostLanded = false;
        _stompGhostFollowing = false;
        _stompHeadLanded = false;
        _headPosition = CopyPositionHigh(Position, _headPosition);
        _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
        _headZ = -16;
        _ghostZ = -16;
        _stompHeadZFixed = (_headZ << 8) | (_stompHeadZFixed & 0xff);
        _stompGhostZFixed = (_ghostZ << 8) | (_stompGhostZFixed & 0xff);
        _stompHeadSpeedZ = 0;
        _stompGhostSpeedZ = 0;
        // beginStomp retains the full aim angle; only animation/radius round
        // it to a cardinal direction.
        _angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
        UpdateFacingAnimations();
        UpdateHeadAngle();
    }

    private void UpdateStompFollowers()
    {
        if (!_stompActive)
        {
            _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
            _ghostZ = BodyZ;
            _stompGhostZFixed = (_ghostZ << 8) | (_stompGhostZFixed & 0xff);
            UpdateFollowingHead();
            return;
        }
        if (!_stompFollowersFalling)
        {
            if (_bodySpeedZ < 0)
            {
                int bodyZ = _bodyZFixed >> 8;
                _headPosition = CopyPositionHigh(Position, _headPosition);
                _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
                _headZ = bodyZ - 16;
                _ghostZ = bodyZ - 16;
                _stompHeadZFixed = (_headZ << 8) | (_stompHeadZFixed & 0xff);
                _stompGhostZFixed = (_ghostZ << 8) | (_stompGhostZFixed & 0xff);
                return;
            }
            _stompFollowersFalling = true;
            // pumpkinHead_head_state0e writes visible80 at the apex.
            _headFollowingPriority = ObjectDrawPriority.FixedHighPriorityZIndex;
            _stompGhostVisible = true;
            _stompGhostSpeedZ = 0;
            _stompHeadSpeedZ = 0;
            // both native follower handlers fall through into their downward
            // state on the apex visit, including its first gravity update.
        }

        if (!_stompGhostLanded)
        {
            _stompGhostLanded = UpdateStompFollower(
                ref _stompGhostZFixed, ref _stompGhostSpeedZ, 0x28);
            _ghostZ = _stompGhostZFixed >> 8;
            if (!_stompGhostLanded)
                _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
        }
        else if (_stompGhostFollowing)
        {
            _ghostPosition = CopyPositionHigh(Position, _ghostPosition);
            _ghostZ = BodyZ;
            _stompGhostZFixed = (_ghostZ << 8) | (_stompGhostZFixed & 0xff);
        }
        else if (_headZ >= -18)
        {
            // the earlier ghost slot observes the preceding head height and
            // changes state now; its first body copy is the following visit.
            _stompGhostFollowing = true;
            _stompGhostVisible = false;
        }
        if (!_stompHeadLanded)
        {
            _stompHeadLanded = UpdateStompFollower(
                ref _stompHeadZFixed, ref _stompHeadSpeedZ, 0x20);
            _headZ = _stompHeadZFixed >> 8;
            if (!_stompHeadLanded)
                _headPosition = CopyPositionHigh(Position, _headPosition);
            else
                _headFollowingPriority = ObjectDrawPriority.BehindLinkZIndex; // state0f -> visible82.
        }
        else
        {
            UpdateFollowingHead();
        }
        if (!_stompHeadLanded || !_stompGhostFollowing)
            return;
        _stompActive = false;
    }

    private static bool UpdateStompFollower(
        ref int zFixed,
        ref int speedZ,
        int gravity)
    {
        zFixed += speedZ;
        speedZ += gravity;
        int target = -16 << 8;
        if (zFixed < target)
            return false;
        // the follower handler writes zh=$f0 only. Its own low byte and
        // vertical speed survive until their next explicit source writers.
        zFixed = target | (zFixed & 0xff);
        return true;
    }

    private void FaceCardinalToward(Vector2 target)
    {
        _angle = CardinalAngleToward(target);
        UpdateFacingAnimations();
    }

    private void UpdateFacingAnimations()
    {
        int cardinal = (_angle + 4) & ObjectAngle.CardinalMask;
        _bodyRadiusX = cardinal is ObjectAngle.Right or ObjectAngle.Left ? 8 : 12;
        _body.SetAnimation(0x0b + (cardinal >> 3));
        // The native head compares its own angle on its following visit.
    }

    private bool UpdateHeadAngle()
    {
        if (_headAngle == _angle) return false;
        _headAngle = _angle;
        _head.SetAnimation(((_angle + 4) & ObjectAngle.CardinalMask) >> 2);
        return true;
    }

    private void UpdateHeadRelativePriority()
    {
        // pumpkinHead_head_state0a calls objectSetPriorityRelativeToLink
        // before copying its body's position and replacing the zh byte.
        _headFollowingPriority = ObjectDrawPriority.RelativeToLink(_headPosition.Y,_headPriorityLinkY,_headZ);
    }

    private void UpdateFollowingHead()
    {
        UpdateHeadRelativePriority();
        FollowBodyHead();
        if (!UpdateHeadAngle()) _head.Advance();
    }

    private void FollowBodyHead()
    {
        // @headZOffsets is indexed by the raw animation parameter, a byte
        // offset into consecutive X/Z pairs (the walking poses use 0, 2, 4).
        int offset = _body.CurrentParameter;
        var pairs = _behavior.PumpkinHeadFollowOffsets;
        if (offset < 0 || offset + 1 >= pairs.Count * 2)
            throw new InvalidOperationException($"Pumpkin head animation parameter ${offset:x2} exceeds @headZOffsets.");
        int At(int index) => (index & 1) == 0 ? pairs[index >> 1].First : pairs[index >> 1].Second;
        int x = unchecked((sbyte)At(offset));
        _headPosition = CopyPositionHigh(OracleObjectMath.CopyPositionWithOffset(Position, new Vector2I(x, 0)), _headPosition);
        _headZ = unchecked((sbyte)At(offset + 1));
        _stompHeadZFixed = (_headZ << 8) | (_stompHeadZFixed & 0xff);
    }

    private static Vector2 CopyPositionHigh(Vector2 source, Vector2 recipient) =>
        source.Floor() + recipient - recipient.Floor();

    private int CardinalAngleToward(Vector2 target) =>
        (OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) & ObjectAngle.CardinalMask;

    private void AdvanceGhostDeath(int frameCounter)
    {
        _frameCounter = frameCounter & 0xff;
        if (_bodyRetired && _ghostInvincibility > 0) _ghostInvincibility--;
        if (_ghostDeathStarted && !_relatedDeathRequested)
        {
            // NO_HEALTH's later visit clears both related ENEMY health
            // bytes; the body's earlier slot cannot retire until next update.
            _relatedDeathRequested = true;
            _bodyHealth = 0;
        }
        _state = BossState.Dying;
        _ghostDeathCounter = NativeBossDeathSequence.Advance(ref _ghostDeathStarted, _ghostDeathCounter,
            _disableLinkCollisionsAndMenu, () => _playSound(SoundId.SndBossDead),
            () => _ghostVisible = !_ghostVisible,
            () => _tryCreatePart(new BossDeathExplosionSpawn(_ghostPosition.Floor(), AgesEnemyId.PumpkinHead,
                _ghostZ, NativeSubid: AgesEnemyId.PumpkinHead, AllocatedByGetFreePartSlot: true)),
            () =>
            {
                Visible = false;
                _state = BossState.Dead;
                _restoreRoomMusic();
            });
        QueueRedraw();
    }

    private bool ApplyGhostHit(Rect2 hitbox, int damage)
    {
        if (_ghostInvincibility > 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox))
        {
            return false;
        }

        _ghostHealth = Math.Max(0, _ghostHealth - Math.Max(1, damage));
        _ghostInvincibility = 0x20;
        _ghostDamageFlash = true;
        _playSound(SoundId.SndBossDamage);
        _ghostHit.Publish();
        return true;
    }

    private EnemyAnimationPlayer BuildAnimation(
        Image source,
        ImportedEnemyDefinition record,
        int palette,
        int initial)
    {
        var player = new EnemyAnimationPlayer(this, record.Animations.Length);
        player.Load(
            source,
            record.Animations,
            record.TileBase,
            palette,
            palette == 5 ? 2 : 5);
        player.SetAnimation(initial);
        return player;
    }
}

internal enum BossState
{
    WaitingForDoors,
    Falling,
    Active,
    PreparingStomp,
    Stomping,
    StompLanded,
    Firing,
    HeadExposed,
    Regenerating,
    Dying,
    Dead
}

internal enum ExposedPhase
{
    LaunchInit,
    Airborne,
    Grabbable,
    GhostFleeInit,
    GhostFlee,
    GhostWaitInit,
    GhostWait,
    GhostRoam,
    GhostSeek
}

internal enum RegenerationPhase
{
    Delay,
    Rising,
    BodyPuff,
    BodyAppearDelay,
    BodyResumeDelay
}
