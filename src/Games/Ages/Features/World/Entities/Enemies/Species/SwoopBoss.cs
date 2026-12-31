
namespace Oracles;

/// <summary>ENEMY_SWOOP $71 native miniboss.</summary>
internal sealed partial class SwoopBoss : EnemyCharacter
{
    internal override bool InitializationPending => !_initialized;
    private bool _initialized;

    private SwoopBehaviorProfile _profile = null!;

    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private Action<int> _playSound = null!;
    private Func<bool> _shuttersClosed = null!;
    private Func<int> _cameraY = null!;
    private Action<int> _screenShake = null!;
    private Action _disableLink = null!;
    private Action _enableLink = null!;
    private RoomEntityManager _world = null!;
    private Action<int, string, Vector2> _showDialogue = null!;
    private Func<bool> _dialogueOpen = null!;
    private Func<long> _animationTick = null!;
    private string _introMessage = string.Empty;
    private SwoopState _state = SwoopState.WaitingForDoors;
    private int _counter;
    private int _attackCounter;
    private int _wingFlapCounter;
    private int _angle;
    private int _bounces;
    private int _zFixed;
    private int _speedZ;
    private Vector2 _stompTarget;
    private bool _introActive = true;
    private bool _deathReady;
    private bool _dying;
    private int _deathCounter;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal RoomEntityManager World => _world;
    internal SwoopState State => _state;
    internal int ZFixed => _zFixed;
    internal bool IntroActive => _introActive;
    internal bool IntroControlsLocked => _introActive && _state != SwoopState.FlyingUp;
    internal int? IntroNativeSubstate => !_initialized || _dying ? null : _state switch
    {
        SwoopState.WaitingForDoors => 0,
        SwoopState.IntroFalling => 1,
        SwoopState.IntroDialogue => 2,
        SwoopState.FlyingUp when _introActive => 3,
        _ => null
    };
    internal int IntroCounter1 => _counter;
    internal int IntroCounter2 => _state == SwoopState.FlyingUp ? _wingFlapCounter : _bounces;
    protected override Vector2 AnimationDrawOffset => new(-16, -16);
    internal override bool CollisionEnabled =>
        base.CollisionEnabled && !_dying &&
        _state is SwoopState.Stomping or
            SwoopState.Grounded or
            SwoopState.Bouncing;

    /// <summary>
    /// Check Enemy.zh against Link.zh in the strict $0e/$07 window before X/Y. Swoop enables collision
    /// throughout descent.
    /// </summary>
    internal bool OverlapsLinkAtCollisionHeight(Vector2 linkPosition) =>
        RoomEntityManager.ObjectCollisionZOverlaps(
            _zFixed >> 8,
            itemZ: 0,
            radius: 0x07) &&
        OverlapsLink(linkPosition);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int> playSound,
        Func<bool> shuttersClosed,
        Func<int> cameraY,
        Action<int> screenShake,
        Action disableLink,
        Action enableLink,
        RoomEntityManager world,
        Action<int, string, Vector2> showDialogue,
        Func<bool> dialogueOpen,
        Func<long> animationTick,
        string introMessage)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _profile = new SwoopBehaviorProfile(record.AssetRoot);
        _room = room;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _playSound = playSound;
        _shuttersClosed = shuttersClosed;
        _cameraY = cameraY;
        _screenShake = screenShake;
        _disableLink = disableLink;
        _enableLink = enableLink;
        _world = world;
        _showDialogue = showDialogue;
        _dialogueOpen = dialogueOpen;
        _animationTick = animationTick;
        _introMessage = introMessage;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record),
            initialAnimation: 2, deferNativeInitialization: true);
        Name = "Swoop";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    internal void PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (_initialized) return;
        ConsumeNativeStandardInit(_random);
        _initialized = true;
        _world.InitializeBossRoomWithExtraGraphics((byte)Record.Id);
        TrySpawnNativePart(new BossShadowSpawn(this, () => _zFixed >> 8,
            () => !IsDead, Size: 1, YOffset: 8), spawns);
    }

    internal void UpdateFrame(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        // enemyCode71 runs normal AI on JUST_HIT, then enemyBoss_dead
        // on NO_HEALTH. The common death owner retains the original slot.
        int invincibilityAtEntry = InvincibilityCounter;
        if (IsDead || BeginFrame(continueDuringHitAndKnockback: true) && !_deathReady)
            return;
        if (!_initialized) { PrepareForScreenTransition(spawns); return; }
        if (_deathReady || _dying)
        {
            _deathCounter = AdvanceBossDeath(_world, Record.Id, ref _dying, _deathCounter, spawns, _zFixed >> 8);
            return;
        }

        switch (_state)
        {
            case SwoopState.WaitingForDoors:
                _disableLink();
                if (_shuttersClosed())
                    BeginIntroFall();
                break;

            case SwoopState.IntroFalling:
                UpdateIntroFall();
                break;

            case SwoopState.IntroDialogue:
                if (!_dialogueOpen())
                {
                    _playSound(SoundId.MusMiniboss);
                    // enemyBoss_beginMiniboss clears both disabled-object and menu flags.
                    _enableLink();
                    BeginFlyingUp();
                }
                break;

            case SwoopState.FlyingUp:
                UpdateFlyingUp(player);
                break;

            case SwoopState.Flying:
                UpdateFlying(player);
                break;

            case SwoopState.Telegraph:
                UpdateTelegraph(player);
                break;

            case SwoopState.Stomping:
                UpdateStomp(player, spawns);
                break;

            case SwoopState.Grounded:
                UpdateGrounded(invincibilityAtEntry);
                break;

            case SwoopState.Bouncing:
                UpdateBounce(player, spawns);
                break;
        }
        QueueRedraw();
    }

    protected override void CompleteKnockbackDeath() => _deathReady = true;

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage) =>
        !_dying && TakeDeferredNoKnockbackHit(sourcePosition, damage);

    internal override bool TakeBurnHit(int damage) =>
        !_dying && TakeDeferredNoKnockbackHit(Position, damage);

    public override void _Draw()
    {
        if (!DrawsAnimation)
            return;
        DrawSetTransform(Vector2.Down * (_zFixed / 256.0f));
        DrawCurrentAnimation();
        DrawSetTransform(Vector2.Zero);
    }

    private void BeginIntroFall()
    {
        _state = SwoopState.IntroFalling;
        _zFixed = ZAboveScreen(_cameraY(), _profile.IntroOffset, _zFixed);
        _speedZ = 0;
        _counter = _profile.IntroDelay;
        _bounces = _profile.IntroLandings;
        Visible = true;
        SetAnimation(2);
    }

    private void UpdateIntroFall()
    {
        if (!UpdateHeight(_profile.IntroGravity))
            return;
        if (_bounces > 0)
        {
            if (--_bounces != 0)
            {
                _speedZ = _profile.IntroBounceSpeed;
                _screenShake(_profile.IntroShake);
                _playSound(SoundId.SndDoorClose);
                return;
            }
            SetAnimation(0);
        }
        if (--_counter != 0)
            return;
        _state = SwoopState.IntroDialogue;
        _showDialogue(0x2f00, _introMessage, Position);
    }

    private void BeginFlyingUp()
    {
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // swoop_flyFurtherUp: visible80.
        _state = SwoopState.FlyingUp;
        _counter = _profile.WingFlaps;
        BeginWingFlap();
    }

    private void BeginWingFlap()
    {
        _wingFlapCounter = _profile.WingPeriod;
        RestartAnimation(3);
        Visible = true;
    }

    private void UpdateFlyingUp(Player player)
    {
        AdvanceAnimation();
        if (AnimationParameter != 0)
        {
            _playSound(SoundId.SndJump);
            _speedZ = _profile.WingSpeed;
        }
        UpdateHeight(_profile.WingGravity);
        if (--_wingFlapCounter != 0)
            return;
        if (--_counter != 0)
        {
            BeginWingFlap();
            return;
        }

        _state = SwoopState.Flying;
        _counter = _profile.InitialTurnDelay;
        _attackCounter = _profile.AttackDelay(AngerLevel());
        _angle = OracleObjectMovement.Shared.RelativeAngle(
            Position, player.Position);
        SetAnimation(0);
        if (_introActive)
        {
            _introActive = false;
            _enableLink();
        }
    }

    private void UpdateFlying(Player player)
    {
        AdvanceAnimation();
        if (AnimationParameter != 0)
        {
            _playSound(SoundId.SndJump);
        }

        // swoop_stateA animates without integrating Z. Its attack gate
        // precedes planar movement and uses objectCheckLinkWithinDistance.
        if (_attackCounter > 0)
            _attackCounter--;
        if (_attackCounter == 0 &&
            Math.Abs(OracleObjectPosition.HighByte(Position.X) - OracleObjectPosition.HighByte(player.Position.X)) +
            Math.Abs(OracleObjectPosition.HighByte(Position.Y) - OracleObjectPosition.HighByte(player.Position.Y)) < 0x30)
        {
            _state = SwoopState.Telegraph;
            _counter = 30;
            return;
        }
        if (--_counter == 0)
        {
            _counter = _profile.TurnDelay;
            _angle = OracleObjectMovement.Shared.RelativeAngle(
                Position, player.Position);
        }
        // the expired turn counter changes this update's movement angle.
        _movement.MoveAtAngle(_angle, _profile.AttackSpeed(AngerLevel()), allowHoles: true);
    }

    private void UpdateTelegraph(Player player)
    {
        AdvanceAnimation();
        AdvanceAnimation();
        if (--_counter == 10)
        {
            int packed = _room.GetPackedPosition(player.Position);
            Vector2 tileCenter = new(
                (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
                (packed >> 4) * OracleRoomData.MetatileSize + 8);
            // swoop_stateB stores masked Y in var32, but the initial angle
            // still uses B/C's unmasked tile centre. Stomping retargets from
            // the stored tile-top Y on its first movement update.
            _stompTarget = tileCenter - Vector2.Down * 8;
            _angle = OracleObjectMovement.Shared.RelativeAngle(
                Position, tileCenter);
        }
        if (_counter != 0)
            return;
        _state = SwoopState.Stomping;
        _speedZ = 0;
        SetAnimation(2);
    }

    private void UpdateStomp(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        if ((OracleObjectPosition.HighByte(Position.X) & 0xfe) != (int)_stompTarget.X ||
            (OracleObjectPosition.HighByte(Position.Y) & 0xfe) != (int)_stompTarget.Y)
        {
            _angle = OracleObjectMovement.Shared.RelativeAngle(
                Position, _stompTarget);
            _movement.MoveAtAngle(_angle, 0x50, allowHoles: true);
        }
        if (!UpdateHeight(0x10))
            return;

        HitGround(spawns);
        if (Health >= 0x0a)
        {
            _state = SwoopState.Grounded;
            ZIndex = ObjectDrawPriority.BehindLinkZIndex; // swoop_setVisible: visible82.
            Visible = true;
            return;
        }

        _state = SwoopState.Bouncing;
        _bounces = (_random.Next().Value & 1) + 1;
        _angle = OracleObjectMovement.Shared.RelativeAngle(
            Position, player.Position);
        _speedZ = -0x100;
    }

    private void UpdateGrounded(int invincibilityAtEntry)
    {
        AdvanceAnimation();
        // swoop_stomp_substate2 checks the current invincibility byte.
        // A hit during a previous bounce does not survive beyond its timer.
        if ((invincibilityAtEntry & 0x7f) == 0 && AnimationParameter == 0)
            return;
        _speedZ = 0;
        BeginFlyingUp();
    }

    private void UpdateBounce(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        _movement.MoveAtAngle(_angle, 0x28, allowHoles: true);
        if (!UpdateHeight(0x10))
            return;
        HitGround(spawns);
        _bounces--;
        if (_bounces > 0)
        {
            // swoop_stomp_substate3 only resets speedZ between bounces;
            // it retains the angle chosen at the initial stomp impact.
            _speedZ = -0x100;
            return;
        }
        _state = SwoopState.Grounded;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // stomp_substate3: visible82.
        Visible = true;
    }

    private bool UpdateHeight(int gravity)
    {
        _zFixed += _speedZ;
        if (_zFixed < 0)
        {
            _speedZ += gravity;
            return false;
        }
        // objectUpdateSpeedZ_paramC clamps Z on landing and returns before
        // changing speedZ. The caller owns any subsequent bounce reset.
        _zFixed = 0;
        return true;
    }

    private void HitGround(ICollection<RoomEntitySpawn> spawns)
    {
        _screenShake(0x30);
        _playSound(SoundId.SndDoorClose);
        Vector2 point = Position + Vector2.Down * 5;
        TerrainInfo terrain = _room.GetTerrainInfo(point);
        byte tile = terrain.Tile;
        if (terrain.Collision == 0x0f || tile is 0xa2 or 0x48)
            return;
        _room.SetPositionTileAndCollision(
            point, 0x48, collision: null, _animationTick());
        spawns.Add(new RockDebrisSpawn(
            new Vector2(
                Mathf.Floor(point.X / 16.0f) * 16 + 8,
                Mathf.Floor(point.Y / 16.0f) * 16 + 8)));
    }

    private int AngerLevel() =>
        Health >= 0x0a ? 0 : Health >= 0x06 ? 1 : 2;

}

internal enum SwoopState
{
    WaitingForDoors,
    IntroFalling,
    IntroDialogue,
    FlyingUp,
    Flying,
    Telegraph,
    Stomping,
    Grounded,
    Bouncing
}

internal sealed class SwoopBehaviorProfile
{
    private readonly Dictionary<string, byte[]> _values = new(StringComparer.Ordinal);

    internal SwoopBehaviorProfile(string assetRoot)
    {
        var table = GeneratedTable.Load(assetRoot + "objects/swoop_tables.tsv",
            new GeneratedTableSchema("Swoop native tables", GeneratedTableKeySemantics.Unique,
                ["profile", "values", "source"], ["profile"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            _values.Add(row.RequiredString(0), Array.ConvertAll(row.SplitRequired(1, ','), value => Convert.ToByte(value, 16)));
            _ = row.RequiredString(2);
        }
        foreach (var (name, count) in new[] { ("intro", 7), ("flight", 7), ("attack-speeds", 3), ("attack-delays", 3) })
            if (!_values.TryGetValue(name, out var values) || values.Length != count)
                throw new InvalidOperationException($"Missing or invalid Swoop profile {name}.");
        if (_values.Count != 4) throw new InvalidOperationException("Unexpected Swoop profile.");
    }

    private byte[] Intro => _values["intro"];
    private byte[] Flight => _values["flight"];
    internal int IntroOffset => Intro[0];
    internal int IntroDelay => Intro[1];
    internal int IntroLandings => Intro[2];
    internal int IntroGravity => Intro[3];
    internal int IntroBounceSpeed => (short)(Intro[4] | Intro[5] << 8);
    internal int IntroShake => Intro[6];
    internal int WingFlaps => Flight[0];
    internal int WingPeriod => Flight[1];
    internal int WingSpeed => (short)(Flight[2] | Flight[3] << 8);
    internal int WingGravity => Flight[4];
    internal int InitialTurnDelay => Flight[5];
    internal int TurnDelay => Flight[6];
    internal int AttackDelay(int anger) => _values["attack-delays"][anger];
    internal int AttackSpeed(int anger) => _values["attack-speeds"][anger];
}
