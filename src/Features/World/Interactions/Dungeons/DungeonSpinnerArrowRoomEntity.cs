
namespace Oracles;

// INTERAC_SPINNER $7d:$02 is a separately allocated interaction. A full
// pool omits it without retrying or preventing the parent from turning.
internal sealed partial class DungeonSpinnerArrowRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Spinner, 2) : null;
    private readonly DungeonSpinnerRoomEntity _parent;
    private readonly EnemyAnimationPlayer _animation;
    private bool _initialized;
    private bool _red;
    public Node2D Node => this;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal int AnimationIndex => _animation.AnimationIndex;
    internal int NativeState => _initialized ? 1 : 0;
    internal int NativeAngle => _red ? 8 : 0;
    internal int NativeAnimationCounter => _initialized ? _animation.RemainingUpdates : 0;
    internal int NativeAnimationParameter => _initialized ? _animation.CurrentParameter : 0;
    internal byte NativeVisibleFlags { get; private set; }
    internal int NativeRenderOamFlags => _red ? 5 : 4;

    internal DungeonSpinnerArrowRoomEntity(DungeonSpinnerRoomEntity parent,DungeonInteractionVisual visual)
    {
        AssetRoot = visual.AssetRoot;
        _parent = parent; Position = parent.Position; Visible = false;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        _animation = new EnemyAnimationPlayer(this,visual.Animations.Length);
        _animation.Load(EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),visual.Animations,visual.TileBase,visual.Palette,
            sourceGrayscaleInverted:visual.SourceGrayscaleInverted,positionedOam:true,paletteVariants:[4,5]);
        _animation.SetAnimation(2);
    }

    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Advance();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Advance();
        return ScreenTransitionPresentation.Visible;
    }
    private void Advance()
    {
        if (!_initialized)
        {
            // spinner_subid02 state0 uses H=D while copying angle, so the
            // fresh child's zero angle survives. Its state1 fallthrough then
            // selects animation3 immediately when the parent angle is$08.
            _initialized = true; NativeVisibleFlags = 0x82; Visible = true;
        }
        if (_red != _parent.Red)
        {
            _red = _parent.Red;
            _animation.SetAnimation(_red ? 3 : 2);
        }
        _animation.Advance(); QueueRedraw();
    }
    internal override void ClearNativeScrollVisibility()
    {
        // the outgoing native draw boundary clears the complete visible byte.
        // state1 only advances the animation; it never reasserts visibility.
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public override void _Draw()
    {
        if (Visible) DrawTexture(_animation.CurrentTextureForPalette(NativeRenderOamFlags),
            _animation.CurrentOffset+SourceOamDrawOffset);
    }
}
