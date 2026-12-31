
namespace Oracles;

/// <summary>INTERAC_COLORED_CUBE $19, with subid selecting its initial orientation.</summary>
internal sealed partial class ColoredCubeRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IColoredCubePuzzleStateSource, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private static readonly int[,] RollAnimations =
    {
        { 0x12, 0x07, 0x13, 0x06 },
        { 0x14, 0x11, 0x15, 0x10 },
        { 0x16, 0x0b, 0x17, 0x0a },
        { 0x18, 0x09, 0x19, 0x08 },
        { 0x1a, 0x0f, 0x1b, 0x0e },
        { 0x1c, 0x0d, 0x1d, 0x0c }
    };
    private static readonly int[] Colors = { 1, 0, 0, 2, 2, 1 };

    private readonly OracleRoomData _room;
    private readonly DungeonInteractionDatabase _data;
    private readonly ColoredCubePuzzleState _puzzle;
    private readonly Action<int> _playSound;
    private readonly Action _roomTileChanged;
    private readonly Func<long> _animationTick;
    private readonly int _initialOrientation;
    private int _orientation;
    private int _pushCounter;
    private int _holeCounter;
    private bool _moving;
    private bool _initialized;
    private int _lastFrame = -1;

    public Node2D Node => this;
    public bool Finished { get; private set; }
    public ColoredCubePuzzleState ColoredCubePuzzleState => _puzzle;
    internal int Orientation => _orientation;
    internal bool Moving => _moving;
    internal int CollisionRadius => _data.CubeCollisionRadius;
    internal int NativeSubId => _initialOrientation;
    internal int NativeState => !_initialized ? 0 : _moving ? 2 : 1;
    internal int NativePushCounter => _pushCounter;
    internal int NativeHoleCounter => _holeCounter;
    internal int NativeAnimationCounter => AnimationCounter;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0x19, _orientation) : null;

    internal ColoredCubeRoomEntity(
        DungeonObjectRecord record,
        DungeonInteractionVisual visual,
        OracleRoomData room,
        DungeonInteractionDatabase data,
        ColoredCubePuzzleState puzzle,
        IReadOnlyDictionary<int, Color[]> cubePalettes,
        Action<int> playSound,
        Action roomTileChanged,
        Func<long> animationTick)
    {
        AssetRoot = visual.AssetRoot;
        _room = room;
        _data = data;
        _puzzle = puzzle;
        _playSound = playSound;
        _roomTileChanged = roomTileChanged;
        _animationTick = animationTick;
        _initialOrientation = record.SubId;
        _orientation = record.SubId;
        Name = "ColoredCubeRoomEntity";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        InitializeVisual(
            visual, record.Position, _orientation,
            paletteOverrides: cubePalettes);
        Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;
        if (!_initialized)
        {
            InitializeCube(frame.Player);
            return;
        }
        if (_moving)
        {
            AdvanceAnimation();
            if (AnimationFrame != _lastFrame)
            {
                _lastFrame = AnimationFrame;
                ApplyAnimationParameter(AnimationParameter, frame.Player);
            }
            QueueRedraw();
            return;
        }

        // interactionDecCounter2 is an unconditional byte decrement. The
        // cracked-floor probe runs only on zero, even after long idle waits.
        _holeCounter = (_holeCounter - 1) & 0xff;
        if (_holeCounter == 0 && _room.GetMetatile(Position) == 0x4d)
        {
                _room.SetPositionTileAndCollision(Position, 0xf3, null, _animationTick());
                _roomTileChanged();
                spawns.Add(new FallingDownHoleSpawn(Position));
                Finished = true;
                return;
        }

        if (!TryGetPushDirection(frame.Player, out Vector2I direction))
        {
            _pushCounter = _data.Constant("cube-push-frames");
            return;
        }
        if (--_pushCounter != 0)
            return;
        if (!DestinationIsOpen(direction))
        {
            _pushCounter = _data.Constant("cube-push-frames");
            return;
        }

        int directionIndex = direction == Vector2I.Up ? 0
            : direction == Vector2I.Right ? 1
            : direction == Vector2I.Down ? 2
            : 3;
        // interactionCode19 clears wRoomCollisions at the old cell for the
        // duration of the roll, then reinstalls $0f at the centered endpoint.
        SetCubeCollision(0x00);
        _moving = true;
        SetAnimation(RollAnimations[_orientation, directionIndex]);
        _lastFrame = AnimationFrame;
        ApplyAnimationParameter(AnimationParameter, frame.Player);
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        PrepareForScreenTransition(null, spawns);

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) InitializeCube(player);
        return ScreenTransitionPresentation.Visible;
    }

    private void InitializeCube(Player? player)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        // INTERAC$19 state0 runs even under text or object freeze. Its shared
        // position/color writes belong to that first interaction pass.
        _initialized = true;
        ResetCounters();
        SetAnimation(_orientation);
        SetCubeCollision(0x0f);
        UpdatePuzzleState(player);
        Visible = true;
    }

    private bool TryGetPushDirection(Player player, out Vector2I direction)
    {
        direction = player.FacingVector;
        if (!player.IsAttemptingObjectPush(direction) || direction == Vector2I.Zero)
            return false;
        if (!OracleObjectMath.TryObjectDirectionWithinDistance(Position, player.PrecisePosition, 0x14, out int towardLink))
            return false;
        return direction == (Vector2I)OracleObjectMath.StrictCardinalVector((towardLink ^ 2) * 8);
    }

    private bool DestinationIsOpen(Vector2I direction)
    {
        Vector2 target = Position + (Vector2)direction * 16.0f;
        TerrainInfo terrain = _room.GetTerrainInfo(target);
        // interactionCheckAdjacentTileIsSolid tests the entire collision
        // byte. Hazard-only bits also reject a roll into a pit or water.
        return terrain.Collision == 0;
    }

    private void ApplyAnimationParameter(int parameter, Player player)
    {
        if ((parameter & 0x80) != 0)
        {
            _orientation = parameter & 0x7f;
            _moving = false;
            ResetCounters();
            Position = new Vector2(
                Mathf.Floor(Position.X / 16.0f) * 16.0f + 8.0f,
                Mathf.Floor(Position.Y / 16.0f) * 16.0f + 8.0f);
            SetAnimation(_orientation);
            SetCubeCollision(0x0f);
            UpdatePuzzleState(player);
            _playSound(_data.Constant("move-block-sound"));
            return;
        }
        Vector2 offset = parameter switch
        {
            2 => Vector2.Up * 4.0f,
            4 => Vector2.Right * 4.0f,
            6 => Vector2.Down * 4.0f,
            8 => Vector2.Left * 4.0f,
            _ => Vector2.Zero
        };
        Position += offset;
    }

    private void UpdatePuzzleState(Player? player)
    {
        _puzzle.CubePosition = _room.GetPackedPosition(Position);
        _puzzle.CubeColor = Colors[_orientation];
        // The native endpoint publication calls objectPreventLinkFromPassing
        // once after restoring collision, not during the intermediate roll.
        if (player is not null)
            LinkObjectBlocking.PreventPassing(player, Position, _data.CubeCollisionRadius, _data.CubeCollisionRadius);
    }

    private void SetCubeCollision(byte collision) =>
        _room.SetPositionTileAndCollision(
            Position,
            _room.GetMetatile(Position),
            collision,
            _animationTick(),
            preserveRenderedTile: true);

    private void ResetCounters()
    {
        _pushCounter = _data.Constant("cube-push-frames");
        _holeCounter = _data.Constant("cube-hole-frames");
    }
}
