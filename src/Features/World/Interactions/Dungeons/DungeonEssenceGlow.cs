
namespace Oracles;

/// <summary>INTERAC_ESSENCE $7f:$02 in reserved interaction $d1.</summary>
internal sealed partial class DungeonEssenceGlow : TransitionOffsetNode2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly DungeonEssence _owner;
    private readonly EnemyAnimationPlayer _animation;
    private readonly NativeInteractionState _state;
    internal bool Initialized { get; private set; }
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Essence, 2) : null;
    internal int Z { get; private set; }
    internal int AnimationFrame => _animation.FrameIndex;
    internal int NativeRenderOamFlags => (InteractionGraphicsHeaders.For(AssetRoot)
        .GetInitialOamFlags(InteractionId.Essence, 2) & 0xf8) | _animation.BasePalette;
    internal int NativeEnabled => _state[0x40];
    internal int NativeParentAddress => _state.Word(0x56);
    internal int NativeAnimationCounter => Initialized ? _animation.RemainingUpdates : 0;
    internal int NativeAnimationParameter => Initialized ? _animation.CurrentParameter : 0;
    internal byte NativeVisibleFlags { get; private set; }
    public Node2D Node => this;
    // the reserved object's enabled=$81 bypasses text/disabled-state filters.
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;

    internal DungeonEssenceGlow(DungeonEssence owner, DungeonInteractionVisual visual, NativeInteractionState state, int parentSlot)
    {
        AssetRoot = visual.AssetRoot;
        _owner = owner;
        Position = owner.Position.Floor(); // objectCopyPosition before parent zh=-$10.
        _state = state;
        state[0x40] = 0x81;
        state[0x41] = 0x7f;
        state[0x42] = 2;
        state.Position = Position;
        state.SetWord(0x56, ((0xd0 + parentSlot) << 8) | 0x40);
        Name = "EssenceGlow_7f02";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // objectSetVisible82.
        Visible = false;
        _animation = new EnemyAnimationPlayer(this, visual.Animations.Length);
        _animation.Load(EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot), visual.Animations,
            visual.TileBase, visual.Palette, sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        _animation.SetAnimation(0);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => Advance(frame.Player);

    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Advance(frame.Player);

    private void Advance(Player player)
    {
        if (player.IsDying) return;
        if (!Initialized) { InitializeState(); return; }
        // reserved $d1 runs before its dynamic parent, so these are the
        // parent's preceding high XYZ bytes, not its next movement result.
        Position = _owner.Position.Floor();
        Z = _owner.DrawZ;
        _state.Position = Position;
        _state[0x4f] = Z;
        _animation.Advance();
        if (_animation.ConsumeParameter() != 0)
        {
            NativeVisibleFlags ^= 0x80;
            Visible = (NativeVisibleFlags & 0x80) != 0;
        }
        QueueRedraw();
    }
    private void InitializeState()
    {
        _state[0x44] = 1; Initialized = true; NativeVisibleFlags = 0x82; Visible = true;
    }
    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }
    public void ReleaseNativeInteractionSlot() => _state.Clear();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { if (!Initialized) InitializeState(); return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden; }
    public override void _Draw()
    { if (Visible) DrawTexture(_animation.CurrentTexture, _animation.CurrentOffset + new Vector2(0, Z) + SourceOamDrawOffset); }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}
