
namespace Oracles;

internal partial class WallmasterCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => !_initialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private WallmasterBehaviorProfile? _behaviorSourceCache;
    private WallmasterBehaviorProfile _behavior => _behaviorSourceCache ??= EnemyBehaviorTables.For(AssetRoot).Wallmaster;
    private WallmasterState _state;
    private int _counter;
    private int _zFixed;
    private int _speedZ;
    private int _remaining;
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private bool _active;
    private Player? _grabbedPlayer;
    private bool _warpRequested;
    private bool _deathPuffPending;
    private WallmasterCharacter? _parent;
    private Func<WallmasterCharacter?>? _spawnChild;
    internal WallmasterCharacter? Child { get; private set; }
    private bool _initialized;
    private bool _drawInitialized;
    internal int? NativeVisibleFlags => !_drawInitialized ? null :
        (Visible ? 0x80 : 0) | 0x40 | ObjectDrawPriority.ToVisibleBucket(ZIndex);

    internal ImportedEnemyDefinition Record { get; private set; }
    internal WallmasterState State => _state;
    internal int Counter => _counter;
    internal int Remaining => _parent?.Remaining ?? _remaining;
    internal int ZFixed => _zFixed;
    internal int CollisionIdentity { get; private set; }
    internal bool WarpRequested => _warpRequested;
    internal override bool CollisionEnabled =>
        base.CollisionEnabled && _active && _grabbedPlayer is null &&
        Math.Abs(_zFixed >> 8) < 7;

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        int remaining, OracleRandom random, WallmasterCharacter? parent = null,
        Func<WallmasterCharacter?>? spawnChild = null)
    {
        AssetRoot = record.AssetRoot;
        if (record.SubId == 0 && (remaining <= 0 || spawnChild is null))
        {
            throw new ArgumentOutOfRangeException(
                nameof(remaining), remaining,
                "A Wallmaster spawner requires a positive source count.");
        }
        Record = record;
        CollisionIdentity = record.Id;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        _room = room;
        _random = random;
        _remaining = remaining;
        _parent = parent;
        _spawnChild = spawnChild;
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain);
        Visible = false;
    }

    internal void InitializeState()
    {
        if (_initialized) return;
        // enemyStandardUpdate loads the spawner's properties and RNG on
        // its state-zero visit, including the restricted scroll pass.
        ConsumeNativeStandardInit(_random);
        _initialized = true;
        _state = Record.SubId == 0 ? WallmasterState.Waiting : WallmasterState.SpawnReady;
        _counter = Record.SubId == 0 ? _behavior.InitialDelayFrames : 0;
    }

    internal void UpdateFrame(Player player, Action<int> soundRequested)
    {
        if (IsDead)
            return;
        if (!_initialized)
        {
            InitializeState();
            return;
        }
        if (BeginFrame()) return;
        switch (_state)
        {
            case WallmasterState.Waiting:
                if (_remaining == 0) { Finish(); return; }
                if (Child is not null) return;
                _counter--;
                if (_counter != 0)
                    return;
                // the subid-$00 spawner always reloads its 120-update delay
                // before testing Link's tile. A blocked spawn therefore waits
                // for the full interval before trying again.
                _counter = _behavior.RetryDelayFrames;
                // getTileCollisionsAtPosition tests the entire collision byte,
                // not only the quadrant under Link.
                if (_room.GetTerrainInfo(player.Position).Collision != 0)
                    return;
                Child = _spawnChild!();
                return;

            case WallmasterState.SpawnReady:
                Position = player.Position.Floor();
                _zFixed = _behavior.SpawnZ << 8;
                _speedZ = 0;
                _active = true;
                _drawInitialized = true;
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                Visible = true;
                _state = WallmasterState.Falling;
                // wallmaster_state8 borrows ENEMY_FLOORMASTER ($35),
                // whose mask admits Link as well as weapons.
                CollisionIdentity = EnemyId.Floormaster;
                soundRequested(SoundId.SndFallInHole);
                break;

            case WallmasterState.Falling:
                FollowGrabbedPlayer();
                if (!OracleObjectMath.UpdateSpeedZ(
                    ref _zFixed, ref _speedZ, _behavior.Gravity))
                {
                    UpdateHighVisibility();
                    break;
                }
                _counter = _behavior.GroundFrames;
                _state = WallmasterState.Grounded;
                break;

            case WallmasterState.Grounded:
                _counter--;
                // wallmaster_stateA restores ENEMY_WALLMASTER ($28) on
                // counter $01, before the post-object collision scan.
                if (_counter == 1)
                    CollisionIdentity = EnemyId.Wallmaster;
                if (_counter == _behavior.CloseHandCounter)
                    SetAnimation(1);
                if (_grabbedPlayer is not null &&
                    _counter < _behavior.CloseHandCounter)
                    _grabbedPlayer.Visible = false;
                if (_counter == 0)
                    _state = WallmasterState.Rising;
                break;

            case WallmasterState.Rising:
                UpdateHighVisibility();
                _zFixed -= _behavior.RisePixelsPerFrame << 8;
                if (_zFixed >= _behavior.SpawnZ << 8)
                    break;
                if (_grabbedPlayer is not null)
                {
                    // stateB clears the live visible bit before requesting
                    // the terminal return, including the carried-Link path.
                    Visible = false;
                    _warpRequested = true;
                    return;
                }
                Visible = false;
                _active = false;
                _state = WallmasterState.Retreat;
                _counter = _behavior.ResetDelayFrames;
                break;

            case WallmasterState.Retreat:
                if (--_counter == 0)
                {
                    _state = WallmasterState.SpawnReady;
                    _speedZ = 0;
                    SetAnimation(0);
                }
                return;
        }
        AdvanceAnimation();
        QueueRedraw();
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
        => base.TakeSwordHit(sourcePosition, damage);

    protected override void CompleteKnockbackDeath()
    {
        _deathPuffPending = true;
        ReleaseParent(killed: true);
        Finish();
    }

    internal override void FinishGale()
    {
        // wallmaster_state_galeSeed clears relatedObj2 without decrementing yh.
        ReleaseParent(killed: false);
        Finish();
    }

    private void ReleaseParent(bool killed)
    {
        if (_parent is null) throw new InvalidOperationException("Wallmaster hand requires its native spawner.");
        _parent.Child = null;
        if (!killed) return;
        _parent._remaining--;
        _parent.Position = new(_parent.Position.X, _parent._remaining);
    }

    internal bool HandleLinkContact(Player player)
    {
        if (_grabbedPlayer is not null || !CollisionEnabled ||
            CollisionIdentity != EnemyId.Floormaster ||
            !OverlapsLink(player.EnemyContactPosition))
        {
            return false;
        }
        _grabbedPlayer = player;
        player.BeginCutsceneControl();
        player.SetScriptedPosition(Position);
        return true;
    }

    internal EnemyDeathPuffSpawn? TakeDeathPuff()
    {
        if (!_deathPuffPending)
            return null;
        _deathPuffPending = false;
        return new EnemyDeathPuffSpawn(Position, EnemyId: Record.Id, SourceEnemy: this);
    }

    internal Player? TakeWarpedPlayer()
    {
        if (!_warpRequested)
            return null;
        _warpRequested = false;
        // keep ownership until the room reload removes this hand. Clearing it
        // here would re-enable collision for the contact pass later in the
        // same update and capture Link a second time.
        return _grabbedPlayer;
    }

    public override void _Draw()
    {
        if (!_active || IsDead)
            return;
        DrawSetTransform(new Vector2(0, GaleCollisionDisabled ? 0 : _zFixed >> 8));
        base._Draw();
        DrawSetTransform(Vector2.Zero);
    }

    private void FollowGrabbedPlayer()
    {
        if (_grabbedPlayer is null)
            return;
        _grabbedPlayer.SetScriptedPosition(Position);
    }

    private void UpdateHighVisibility()
    {
        int z = _zFixed >> 8;
        if (z < _behavior.FlickerBelowZ)
            Visible = !Visible;
        else if (z < _behavior.VisibleBelowZ)
            Visible = true;
    }
}

internal enum WallmasterState
{
    Uninitialized = 0,
    Waiting = 1,
    SpawnReady = 8,
    Falling = 9,
    Grounded = 10,
    Rising = 11,
    Retreat = 12
}
