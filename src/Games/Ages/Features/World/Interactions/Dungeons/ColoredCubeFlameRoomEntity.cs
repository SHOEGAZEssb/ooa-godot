
namespace Oracles;

internal sealed partial class ColoredCubeFlameRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization, INativeInteractionRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly ColoredCubePuzzleState _puzzle;
    private readonly OracleRuntimeState _runtime;
    private NativeInteractionState? _slot;
    private int _nativeVisibleFlags;
    internal bool Initialized => _initialized;
    internal int NativeVisibleFlags => _nativeVisibleFlags;
    internal int NativeAnimationCounter => AnimationCounter;
    internal int NativeAnimationParameter => AnimationParameter;
    internal int NativeRenderOamFlags =>
        InteractionGraphicsHeaders.For(AssetRoot).GetRenderOamFlags(0x1a, 0, SourcePalettes[_palette]);
    internal Texture2D RenderTexture => TextureForPalette(SourcePalettes[_palette]);
    public bool NativeInitializationPending => !_initialized;
    private static readonly int[] SourcePalettes = [2, 3, 1];
    private int _palette;
    private bool _initialized;

    public Node2D Node => this;
    internal int Palette => _palette;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized && _puzzle.CubePosition != 0
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0x1a, 0) : null;

    internal ColoredCubeFlameRoomEntity(
        DungeonObjectRecord record,
        DungeonInteractionVisual visual,
        ColoredCubePuzzleState puzzle, OracleRuntimeState runtime)
    {
        AssetRoot = visual.AssetRoot;
        _puzzle = puzzle;
        _runtime = runtime;
        Name = $"ColoredCubeFlame_{record.Group}_{record.Room:x2}_{record.Order}";
        InitializeVisual(visual, record.Position, palette: SourcePalettes[0],
            deferAnimationInitialization: true, paletteVariants: SourcePalettes);
        Visible = false;
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(_runtime, slot);
        _slot[0x40] = 1;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _slot?.Clear();
        _slot = null;
    }

    internal override void ClearNativeScrollVisibility()
    {
        _nativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => UpdateState();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // updateInteractions dispatches state0 during scrolling. The cube's
        // earlier state0 publishes wRotatingCubePos/Color; an unlit flame still
        // initializes its palette, then falls through to objectSetInvisible.
        if (!_initialized) UpdateState();
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void UpdateState()
    {
        if (!_initialized)
        {
            if (_puzzle.CubePosition == 0) return;
            _palette = _puzzle.CubeColor & 0x7f;
            SetAnimation(0);
            _nativeVisibleFlags = 0x82;
            _initialized = true;
        }
        ApplyPuzzleState(advanceAnimation: true);
    }

    private void ApplyPuzzleState(bool advanceAnimation)
    {
        Visible = (_puzzle.CubeColor & 0x80) != 0;
        _nativeVisibleFlags = Visible ? _nativeVisibleFlags | 0x80 : _nativeVisibleFlags & 0x7f;
        if (!Visible)
            return;
        _palette = _puzzle.CubeColor & 0x7f;
        if (advanceAnimation)
            // Native color changes replace oamFlags, not the animation cursor.
            AdvanceAnimation();
        QueueRedraw();
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    public override void _Draw()
    {
        if (Visible && HasAnimationFrames)
            DrawTexture(RenderTexture,
                new Vector2(-16, -16) + TransitionDrawOffset);
    }
}
