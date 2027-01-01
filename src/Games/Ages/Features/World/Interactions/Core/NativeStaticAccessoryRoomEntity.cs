namespace Oracles;

// INTERAC_ACCESSORY $63, var03=0. State zero loads graphics and falls
// through to the same parent-relative $f400 follow/deletion handler.
internal partial class NativeStaticAccessoryRoomEntity : TransitionOffsetNode2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    private readonly NativeAccessoryAttachment _native;
    private readonly NpcCharacter _parent;
    private readonly int _subid, _animationCounter, _animationParameter;
    private readonly int _renderPalette;
    internal int NativeRenderOamFlags =>
        InteractionGraphicsHeaders.For(AssetRoot).GetRenderOamFlags(AgesInteractionId.Accessory,_subid, _renderPalette);
    private readonly Texture2D _texture;
    private readonly Vector2 _frameOffset;
    private int _z;
    public Node2D Node => this;
    public bool Finished => _native.Finished;
    internal bool Active => !Finished;
    internal Texture2D CurrentTexture => _texture;
    internal Vector2I CurrentAnimationTextureSize => new(CurrentTexture.GetWidth(), CurrentTexture.GetHeight());
    public bool NativeInitializationPending => _native.Pending;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _native.PendingGraphicsHeader;

    internal NativeStaticAccessoryRoomEntity(RoomEntityManager owner, NpcCharacter parent, int subid,
        string sprite, int tileBase, int palette, string animation, Func<bool> retained, string name)
    {
        _native = new(owner, parent, subid, false, retained); _parent = parent; _subid = subid;
        _renderPalette = palette;
        AssetRoot = AgesGameContent.AssetRoot; Name = name; Visible = false;
        var frame = OracleGraphicsCache.GetAnimationDefinition(animation).Frames[0];
        (_texture, _frameOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{sprite}.png"), frame.EncodedOam,
            tileBase, palette, null, true);
        _animationCounter = frame.Duration; _animationParameter = frame.Parameter;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
    }

    public void BindNativeInteractionSlot(int slot) => _native.Bind(slot);

    public void ReleaseNativeInteractionSlot()
    {
        _native.Release(); Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_native.Visit(() =>
        {
            _native.Slot![0x60] = _animationCounter;
            _native.Slot[0x61] = _animationParameter;
        }, () => Visible = false)) return;
        _z = _parent.NativeState is { } source ? unchecked((sbyte)source[0x4f]) : (int)MathF.Floor(_parent.ScriptDrawOffset.Y);
        _native.Copy(0, -12, _z);
        Position = _native.Slot!.Position.Floor(); Visible = true; QueueRedraw();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) UpdateFrame(default, spawns);
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public override void _Draw()
    {
        if (!Finished && Visible)
            DrawTexture(CurrentTexture, _frameOffset + _parent.SourceOamWrapOffset + new Vector2(0, _z) + TransitionDrawOffset);
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}
