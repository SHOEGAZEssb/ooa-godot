
namespace Oracles;

/// <summary>
/// ENEMY_VINE_SPROUT $62 holds its tile until a 20-update push. Restore it before 21 SPEED_c0 steps, then
/// center and persist on visit $16.
/// </summary>
internal sealed partial class VineSproutRoomEntity : TransitionOffsetNode2D,
    IRoomEntity,
    IFixedRoomEntity,
    IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    ISwitchHookEnemy, ISwitchHookHittableRoomEntity, ITerrainShadowSource
{
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    private readonly VineSproutDatabase _database;
    private readonly VineSproutRecord _record;
    private readonly OracleRoomData _room;
    private readonly OracleSaveData _save;
    private readonly Action<int> _playSound;
    private readonly Action _roomTileChanged;
    private readonly Func<long> _animationTick;
    private readonly EnemyAnimationPlayer _animation;
    private readonly OracleRandom _random;
    private readonly OracleRuntimeState? _memory;
    private int _pushCounter;
    private int _moveCounter;
    private int _moveAngle;
    private byte _underlyingTile;
    private int _occupiedPackedPosition = -1;
    private bool _initialized;
    private bool _moving;
    private bool _hookActive;
    private int _hookSubstate, _hookZFixed, _hookSpeedZ;

    internal int NativeState => !_initialized ? 0 : _hookActive ? 3 : _moving ? 4 : 1;
    int? ITerrainShadowSource.TerrainShadowZHigh => _initialized ? _hookZFixed >> 8 : null;
    internal int? NativeRenderOamFlags => EnemyDefinitionDatabase.For(AssetRoot)
        .NativeOamFlags(AgesEnemyId.VineSprout, _record.SubId) is byte flags ?
            (flags & 0xf8) | _animation.BasePalette : null;
    // The native scroll renderer clears the entire visibility register.
    // The state-zero owner is the only explicit show operation.
    internal int NativeRenderVisibleFlags => Visible
        ? 0xc0 | ObjectDrawPriority.ToVisibleBucket(ZIndex) : 0;
    internal int NativeSubstate => _hookSubstate;
    internal int NativeZFixed => _hookZFixed;
    internal int NativeSubId => _record.SubId;
    internal int NativeCounter => !_initialized ? 0 : _moving ? _moveCounter : _pushCounter;

    public Node2D Node => this;
    internal bool Moving => _moving;
    internal int PushCounter => _pushCounter;
    internal int MoveCounter => _moveCounter;
    internal int PersistedPosition =>
        _save.ReadWramByte(VineSproutDatabase.PositionAddress + _record.SubId);
    public bool Finished { get; private set; }

    internal VineSproutRoomEntity(
        VineSproutDatabase database,
        VineSproutRecord record,
        OracleRoomData room,
        OracleSaveData save,
        Vector2 position,
        Action<int> playSound,
        Action roomTileChanged,
        Func<long> animationTick,
        OracleRandom random,
        OracleRuntimeState? memory = null)
    {
        AssetRoot = room.AssetRoot;
        _database = database;
        _record = record;
        _room = room;
        _save = save;
        _playSound = playSound;
        _roomTileChanged = roomTileChanged;
        _animationTick = animationTick;
        _random = random;
        _memory = memory;
        _pushCounter = record.PushDelay;
        Position = position;
        Visible = false;
        Name = $"VineSprout_{record.SubId:x2}";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(
            EnemyVisualSource.LoadComposite([record.Sprite], AgesGameContent.AssetRoot),
            [record.Animation],
            record.TileBase,
            record.Palette,
            sourceGrayscaleInverted: record.SourceGrayscaleInverted);
        _animation.SetAnimation(0);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = spawns;
        InitializeStateZero();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = spawns;
        if (!_initialized)
        {
            InitializeStateZero();
            return;
        }
        if (_hookActive)
        {
            UpdateHookExchange();
            return;
        }
        if (!_moving)
        {
            if (UpdateResting(frame.Player, spawns))
                UpdatePush(frame.Player);
            return;
        }

        // The moving sprout resolves Link's post-movement overlap before
        // applying its own velocity. The native helper writes high bytes only.
        LinkObjectBlocking.PreventPhysicalOverlap(frame.Player, Position,
            _record.CollisionRadiusY, _record.CollisionRadiusX);
        // vineSprout_state4 decrements after collision; its zero visit centres without
        // applying velocity. Acceptance in state1 never moves this update.
        if (--_moveCounter != 0)
        {
            var walls = EnemyAdjacentWallResolver.Shared.ProbeTopDown(Position, _moveAngle,
                point => point.X < 0 || point.X >= _room.Width || point.Y < 0 || point.Y >= _room.Height ||
                    _room.IsSolidForEnemyMovement(point, holesAreWalls: true));
            Vector2 precise = Position;
            EnemyTerrainMovement.ApplyGivenAdjacentWalls(ref precise, _moveAngle,
                NativeObjectMovement.Velocity(_memory, _record.SpeedRaw, _moveAngle), walls, _record.SpeedRaw);
            Position = precise;
            QueueRedraw();
            return;
        }

        Position = CenterOnTile(Position);
        _moving = false;
        _pushCounter = _record.PushDelay;
        OccupyTile();
    }

    public bool ApplySwitchHookHit(SwitchHookItem hook, Vector2 linkPosition)
    {
        if (!_initialized || Finished || _hookActive) return false;
        var collisions = ObjectCollisionDatabase.For(AssetRoot);
        if (!collisions.EnemyEnabled(AgesEnemyId.VineSprout, ItemCollisionType.SwitchHook) ||
            !RoomEntityManager.ObjectCollisionZOverlaps(_hookZFixed >> 8, hook.ZHigh, 7)) return false;
        var radius = new Vector2(_record.CollisionRadiusX, _record.CollisionRadiusY);
        if (!RoomEntityManager.ObjectCollisionXYOverlaps(new Rect2(Position - radius, radius * 2), hook.CollisionBounds))
            return false;
        if (collisions.Effect(collisions.EnemyMode(AgesEnemyId.VineSprout), ItemCollisionType.SwitchHook) != CollisionEffect.SwitchHook)
            throw new InvalidOperationException("Vine Sprout must use native Switch Hook effect $2e.");
        BeginSwitchHook(linkPosition);
        hook.LatchEnemy(this);
        return true;
    }

    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !Finished &&
        _hookActive && _hookSubstate < 3;
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition)
    {
        // collisionEffect2e selects state $03 and disables collision immediately.
        // The next enemy visit, not the item collision pass, restores the tile.
        if (_moving) _pushCounter = _moveCounter;
        _moving = false;
        _hookActive = true;
        _hookSubstate = 0;
    }
    public void CopySwitchHookPosition(Vector2 position, int zHigh)
    {
        Position = OracleObjectMath.CopyPositionHighRetainingFraction(position, Position);
        _hookZFixed = (zHigh << 8) | (_hookZFixed & 0xff);
        QueueRedraw();
    }
    public void SwapSwitchHook() => _hookSubstate = 2;
    public void ReleaseSwitchHook() { if (SwitchHookHeld) _hookSubstate = 3; }

    private void UpdateHookExchange()
    {
        switch (_hookSubstate)
        {
            case 0:
                RestoreTile();
                _hookSubstate = 1;
                break;
            case 2:
                Position = CenterOnTile(Position);
                break;
            case 3:
                if (OracleObjectMath.UpdateSpeedZ(ref _hookZFixed, ref _hookSpeedZ, 0x20))
                {
                    _hookActive = false;
                    Position = CenterOnTile(Position);
                    OccupyTile();
                }
                break;
        }
        QueueRedraw();
    }

    private void InitializeStateZero()
    {
        if (_initialized) return;
        _random.Next(); // enemyStandardUpdate's var3d precedes enemyCode62.
        _initialized = true;
        Position = _database.ResolvePosition(_record.SubId,_room,_save);
        Visible = true;
        OccupyTile();
    }

    private bool UpdateResting(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        bool jumpingDownCliff = player.LedgeJumpPhase is
            LedgeJumpState.Airborne or
            LedgeJumpState.AirborneBeforeScroll or
            LedgeJumpState.AirborneAfterScroll;
        if (jumpingDownCliff)
        {
            // vineSprout_linkJumpingDownCliff restores the tile throughout
            // LINK_STATE_JUMPING_DOWN_LEDGE, then destroys the sprout only
            // inside the source's signed Z and high-byte overlap windows.
            RestoreTile();
            if (!OverlapsLink(player.Position) ||
                player.LedgeZ < -_record.CliffGroundProximity ||
                player.LedgeZ >= 0)
            {
                return false;
            }

            spawns.Add(new RockDebrisSpawn(
                Position,
                _record.CliffDebrisInteraction));
            _database.ResetPosition(_record.SubId, _save);
            Finished = true;
            return false;
        }

        // state 1 also leaves the underlying tile restored while Link is
        // already inside the sprout, then reclaims it after he leaves.
        if (OverlapsLink(player.Position))
        {
            RestoreTile();
            return false;
        }

        if (_occupiedPackedPosition < 0)
            OccupyTile();
        return true;
    }

    private void UpdatePush(Player player)
    {
        // vineSprout_state1 runs in the enemy pass and reads live game keys/
        // wLinkAngle. Front-tile interaction may have been skipped while Link
        // was in the air earlier in this same update.
        var input = player.Inventory.RuntimeState;
        Vector2I direction = player.FacingVector;
        if (input.ReadField("wLinkAngle") == 0xff || player.ActiveTransformation != 0 ||
            player.CompanionRideActive || !player.NativeNormalStateForInteraction || player.ItemCreationZFixed < 0 ||
            player.TopDownSwimming || player.GrabStateActive || (input.ReadField("wGameKeysPressed") & 3) != 0)
        {
            ResetPush();
            return;
        }

        Vector2 delta = Position.Floor() - player.EnemyContactPosition;
        bool centered = direction.X == 0
            ? Mathf.Abs(delta.X) <= 4.0f
            : Mathf.Abs(delta.Y) <= 4.0f;
        if (!centered || Mathf.Abs(delta.X) + Mathf.Abs(delta.Y) >= 0x12 ||
            delta.Dot(direction) <= 0.0f)
        {
            ResetPush();
            return;
        }

        _pushCounter--;
        if (_pushCounter != 0)
            return;

        Vector2 destination = Position + (Vector2)direction *
            OracleRoomData.MetatileSize;
        if (_room.GetTerrainInfo(destination).Collision != 0)
        {
            ResetPush();
            return;
        }

        RestoreTile();
        _moveAngle = InteractableTilePushGeometry.DirectionIndex(direction) * 8;
        _moveCounter = _record.MoveFrames;
        _moving = true;
        _playSound(SoundId.SndMoveBlock);
    }

    public new void SetTransitionDrawOffset(Vector2 offset) =>
        base.SetTransitionDrawOffset(offset);

    public override void _Draw()
    {
        if (Visible && _animation.HasFrames)
        {
            DrawTexture(
                _animation.CurrentTexture,
                new Vector2(-16, -16 + (_hookZFixed >> 8)) + TransitionDrawOffset);
        }
    }

    private void OccupyTile()
    {
        _underlyingTile = _room.GetMetatile(Position);
        _occupiedPackedPosition = _room.GetPackedPosition(Position);
        _room.SetPositionTileAndCollision(
            Position,
            0x00,
            0x0f,
            _animationTick(),
            // vineSprout_updateTileAtPosition writes wRoomLayout and
            // wRoomCollisions directly after the BG has been drawn. `$00 is
            // logical state only; the normal metatile under the sprout stays
            // visible.
            preserveRenderedTile: true);
        _database.PersistPosition(_record.SubId, Position, _save);
        _roomTileChanged();
    }

    private void RestoreTile()
    {
        if (_occupiedPackedPosition < 0)
            return;
        Vector2 position = new(
            (_occupiedPackedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (_occupiedPackedPosition >> 4) * OracleRoomData.MetatileSize + 8);
        _room.SetPositionTileAndCollision(
            position, _underlyingTile, 0x00, _animationTick());
        _occupiedPackedPosition = -1;
        _roomTileChanged();
    }

    private void ResetPush() => _pushCounter = _record.PushDelay;

    private bool OverlapsLink(Vector2 linkPosition)
    {
        Vector2 delta = Position - linkPosition;
        return Mathf.Abs(delta.X) <= _record.CliffOverlapRadius &&
            Mathf.Abs(delta.Y) <= _record.CliffOverlapRadius;
    }

    private static Vector2 CenterOnTile(Vector2 position) => new(
        Mathf.Floor(position.X / OracleRoomData.MetatileSize) *
            OracleRoomData.MetatileSize + 8,
        Mathf.Floor(position.Y / OracleRoomData.MetatileSize) *
            OracleRoomData.MetatileSize + 8);
}
