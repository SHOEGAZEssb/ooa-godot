
namespace Oracles;

internal abstract partial class AnimatedDecorationRoomEntity : TransitionOffsetNode2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
    IRoomEntityLifetime, INativeObjectGraphicsInitialization
{
    private readonly EnemyAnimationPlayer _animation;
    private readonly Vector2? _drawOrigin;
    private readonly OracleRuntimeState _runtime;
    private readonly int _id, _subid;
    private readonly Func<bool> _admitted;
    private readonly bool _positionedOam;
    private readonly byte _visibleFlags;
    private readonly Action? _onInitialized;
    private NativeInteractionState? _native;
    public Node2D Node => this;
    internal int AnimationFrame => _animation.FrameIndex;
    internal int NativeRenderOamFlags => (InteractionGraphicsHeaders.For(AssetRoot)
        .GetInitialOamFlags(_id,_subid) & 0xf8) | _animation.BasePalette;
    internal Texture2D Texture => _animation.CurrentTexture;
    internal Vector2 FrameOffset => _animation.CurrentOffset;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && (_native?[0x44] ?? 0) == 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(_id, _subid) : null;

    protected AnimatedDecorationRoomEntity(string assetRoot, string name, Vector2 position,
        string sprite, string animation, int tileBase, int palette, OracleRuntimeState runtime,
        int id, int subid, Func<bool> admitted, Vector2? drawOrigin = null,
        bool positionedOam = false, byte visibleFlags = 0x83,
        IReadOnlyDictionary<int, Color[]>? paletteOverrides = null, Action? onInitialized = null)
    {
        AssetRoot = assetRoot;
        Name = name;
        _runtime = runtime; _id = id; _subid = subid; _admitted = admitted;
        Position = position;
        Visible = false;
        ZIndex = ObjectDrawPriority.FromVisible(visibleFlags);
        _positionedOam = positionedOam;
        _visibleFlags = visibleFlags;
        _onInitialized = onInitialized;
        _drawOrigin = drawOrigin;
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(EnemyVisualSource.LoadComposite([sprite], assetRoot), [animation], tileBase, palette,
            paletteOverrides: paletteOverrides, positionedOam: positionedOam);
        _animation.SetAnimation(0);
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _native = new(_runtime, slot);
        _native.Clear();
        _native[0x40] = 1; _native[0x41] = _id; _native[0x42] = _subid;
        _native.Position = Position;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _native?.Clear(); Finished = true; Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (NativeInitializationPending)
        {
            // decoration.s initializes graphics and publishes its visibility
            // before the source-specific state-zero flag predicate.
            _native![0x44] = 1;
            _native[0x5a] = _visibleFlags;
            if (!_admitted()) { ReleaseNativeInteractionSlot(); return; }
            Visible = true;
            _onInitialized?.Invoke();
            QueueRedraw();
        }
        else _animation.Advance();
        _native![0x60] = _animation.RemainingUpdates;
        _native[0x61] = _animation.CurrentParameter;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) UpdateFrame(default, spawns);
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public override void _Draw()
    {
        if (Visible && _animation.HasFrames)
            DrawTexture(_animation.CurrentTexture,
                _positionedOam ? _animation.CurrentOffset + SourceOamDrawOffset :
                (_drawOrigin ?? -_animation.CurrentTexture.GetSize() / 2.0f) + TransitionDrawOffset);
    }
}
