namespace Oracles;

// interactionCode7c. The parked trampoline is a collision override, its
// graphics come from the interaction even while it moves across the floor.
internal sealed partial class TrampolineRoomEntity : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private const byte Tile = 0x07, Collision = 0x14;
    private const int PushFrames = 30, MoveFrames = 32, Radius = 7, BounceRadius = 10;
    private readonly OracleRoomData _room;
    private readonly SeasonsGameplaySession _session;
    private readonly int[] _ceiling;
    private int _push, _moving, _angle;
    private bool _initialized, _parked, _animating, _fellFromAbove;
    private byte _original;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0x7c, 0) : null;
    internal bool InitializationPending => !_initialized;
    internal bool Parked => _parked;
    internal int NativeState => !_initialized ? 0 : !_parked ? 1 : _moving != 0 ? 3 : _animating ? 4 : 2;
    internal int NativeCounter1 => _moving != 0 ? _moving : _push;
    internal int NativeAngle => _angle;

    internal TrampolineRoomEntity(NativeObjectInstruction source, OracleRoomData room, SeasonsGameplaySession session,
        DungeonInteractionVisual visual)
    {
        _room = room;
        _session = session;
        var masks = GeneratedTable.Load(room.AssetRoot + "objects/trampoline_ceilings.tsv",
            new("trampoline_group4Warps", GeneratedTableKeySemantics.Unique,
                ["room","ceiling-masks","source"], ["room"], headerRequired:true));
        var row = masks.Rows.Single(r => r.HexByte(0) == room.Id);
        _ceiling = row.SplitRequired(1, ',').Select(int.Parse).ToArray();
        if (_ceiling.Length != room.HeightInTiles) throw row.Invalid(1, "one ceiling mask per row");
        InitializeVisual(visual, new(source.X, source.Y), deferAnimationInitialization: true);
        Visible = false;
        ZIndex = ObjectDrawPriority.FromVisible(0x82);
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Visible;
    }

    private void Initialize()
    {
        if (_initialized) return;
        // interactionCode7c state $00 initializes graphics before becoming
        // visible. The shared object dispatcher admits a cold header first.
        _initialized = true;
        SetAnimation(0);
        Visible = true;
    }

    private void Park()
    {
        _parked = true;
        _original = _room.GetMetatile(Position);
        _room.SetStorageTileAndCollision(_room.GetPackedPosition(Position), Tile, Collision, _session.Entities.AnimationTick());
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var player = frame.Player;
        if (!_initialized) { Initialize(); return; }
        if (_moving != 0)
        {
            Position = NativeObjectMovement.ApplySpeed(_session.Memory, OracleObjectPosition.FromPixels(Position),
                ObjectSpeed.Speed80, _angle).PrecisePosition;
            LinkObjectBlocking.PreventPassing(player, Position.Floor(), Radius, Radius);
            if (--_moving == 0) Park();
            return;
        }
        if (!_parked)
        {
            // state $01 waits for scroll mode $01 before installing the tile.
            if ((_session.Memory.ReadField("wScrollMode") & 1) != 0) Park();
            return;
        }
        if (_animating)
        {
            AdvanceAnimation();
            _animating = AnimationParameter != 0xff;
            return;
        }
        int z = (sbyte)player.ObjectZHigh;
        if (z != 0)
        {
            if (!OracleObjectMath.ObjectContainsPoint(Position, player.PrecisePosition, BounceRadius, BounceRadius))
                return;
            if (z < -24) _fellFromAbove = true;
            if (z < -4) return;
            if (!_fellFromAbove && !_session.Transitions.IsTransitioning && !player.TrampolineActive)
            {
                int packed = _room.GetPackedPosition(Position);
                bool blocked = (_ceiling[packed >> 4] & (0x8000 >> (packed & 15))) != 0;
                player.LaunchFromTrampoline(Position, blocked);
            }
            SetAnimation(0);
            _animating = true;
            _session.Entities.OnSoundRequested(SoundId.SndJump);
            return;
        }

        _fellFromAbove = false;
        if (!LinkObjectBlocking.PreventPassing(player, Position, Radius, Radius) ||
            !player.IsAttemptingCenteredObjectPush ||
            !OracleObjectMath.ObjectCenteredOnEitherAxis(Position, player.PrecisePosition, 4))
        {
            _push = PushFrames;
            return;
        }
        player.SetNativePushAnimationOverride(1);
        _push = (_push - 1) & 255;
        if (_push != 0 || !OracleObjectMath.TryObjectDirectionWithinDistance(Position, player.PrecisePosition, 0x28, out int towardLink)) return;
        int angle = (towardLink ^ 2) * 8;
        if (_room.GetTerrainInfo(Position + Direction(angle) * OracleRoomData.MetatileSize).Collision != 0) return;
        _room.SetStorageTileAndCollision(_room.GetPackedPosition(Position), _original, 0, _session.Entities.AnimationTick());
        _angle = angle;
        _moving = MoveFrames;
        _push = PushFrames;
        _session.Entities.OnSoundRequested(SoundId.SndMoveBlock);
    }

    private static Vector2 Direction(int angle) => (angle >> 3) switch
    {
        0 => Vector2.Up, 1 => Vector2.Right, 2 => Vector2.Down, _ => Vector2.Left
    };
}
