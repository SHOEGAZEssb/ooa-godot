
namespace Oracles;

// decoration.s: $80:$09/$0a. State0 initializes graphics without advancing
// animation. State1 calls interactionAnimate; ordinary interaction gates apply.
internal sealed partial class FountainDecorationRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly EnemyAnimationPlayer _animation;
    private bool _initialized;
    private readonly System.Action? _loadPalette;
    internal FountainPlacement Placement { get; }
    internal bool RuinedPalette { get; }
    internal int AnimationFrame => _animation.FrameIndex;
    internal Texture2D Texture => _animation.CurrentTexture;
    internal Vector2 FrameOffset => _animation.CurrentOffset;
    public Node2D Node => this;

    internal FountainDecorationRoomEntity(FountainPlacement placement, FountainDatabase data, OracleSaveData? save,System.Action? loadPalette=null)
    {
        AssetRoot = data.AssetRoot;
        Placement = placement;
        _loadPalette=loadPalette;
        Name = $"Fountain_{placement.SubId:x2}";
        Position = placement.Position;
        // The basin keeps visible83; the stream switches to visible80.
        ZIndex = placement.SubId == 9 ? ObjectDrawPriority.FixedLowPriorityZIndex
            : ObjectDrawPriority.FixedHighPriorityZIndex;
        RuinedPalette = data.UsesRuinedPalette(placement.Group, placement.Room, save);
        FountainVisual visual = data.Visual(placement.SubId);
        _animation = new(this, 1);
        _animation.Load(OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{visual.Sprite}.png"),
            [visual.Animation], visual.TileBase, visual.Palette,
            paletteOverrides: data.Palettes(RuinedPalette), positionedOam: true);
        _animation.SetAnimation(0);
        Visible = false;
    }

    private void InitializeState()
    {
        if(_initialized)return;
        _initialized = true;
        Visible = true;
        if(Placement.SubId==10)_loadPalette?.Invoke();
        QueueRedraw();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) InitializeState();
        else _animation.Advance();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeState();
        return ScreenTransitionPresentation.Visible;
    }

    public new void SetTransitionDrawOffset(Vector2 offset) => base.SetTransitionDrawOffset(offset);
    public override void _Draw() => DrawTexture(_animation.CurrentTexture,
        _animation.CurrentOffset + SourceOamDrawOffset);
}
