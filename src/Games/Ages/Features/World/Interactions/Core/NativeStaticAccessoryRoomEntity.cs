namespace Oracles;

// INTERAC_ACCESSORY $63, var03=0. State zero loads graphics and falls
// through to the same parent-relative $f400 follow/deletion handler.
internal partial class NativeStaticAccessoryRoomEntity : TransitionOffsetNode2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    private readonly RoomEntityManager _owner;
    private readonly NpcCharacter _parent;
    private readonly Func<bool> _retained;
    private readonly int _subid, _animationCounter, _animationParameter;
    private readonly int _renderPalette;
    internal int NativeRenderOamFlags =>
        (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(AgesInteractionId.Accessory,_subid) & 0xf8) | _renderPalette;
    private readonly Texture2D _texture;
    private readonly Vector2 _frameOffset;
    private NativeInteractionState? _slot;
    private int _z;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    internal bool Active => !Finished;
    internal Vector2I CurrentAnimationTextureSize => new(_texture.GetWidth(), _texture.GetHeight());
    public bool NativeInitializationPending => !Finished && (_slot?[0x44] ?? 0) == 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(AgesInteractionId.Accessory, _subid) : null;

    internal NativeStaticAccessoryRoomEntity(RoomEntityManager owner, NpcCharacter parent, int subid,
        string sprite, int tileBase, int palette, string animation, Func<bool> retained, string name)
    {
        _owner = owner; _parent = parent; _retained = retained; _subid = subid;
        _renderPalette = palette;
        AssetRoot = AgesGameContent.AssetRoot; Name = name; Visible = false;
        var frame = OracleGraphicsCache.GetAnimationDefinition(animation).Frames[0];
        (_texture, _frameOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{sprite}.png"), frame.EncodedOam,
            tileBase, palette, null, true);
        _animationCounter = frame.Duration; _animationParameter = frame.Parameter;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(_owner.RuntimeState, slot); _slot.Clear();
        _slot[0x40] = 1; _slot[0x41] = AgesInteractionId.Accessory; _slot[0x42] = _subid;
        _slot.SetWord(0x56, 0xd040 + 0x100 * _owner.InteractionSlot(_parent));
    }

    public void ReleaseNativeInteractionSlot()
    {
        _slot?.Clear(); Finished = true; Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        var slot = _slot!;
        if (NativeInitializationPending)
        {
            slot[0x44] = 1;
            slot[0x60] = _animationCounter;
            slot[0x61] = _animationParameter;
        }
        if (!GodotObject.IsInstanceValid(_parent) || !_parent.Active || !_retained() ||
            _parent.NativeState is { } parent && (parent[0x40] == 0 || parent[0x7b] != 0))
        { ReleaseNativeInteractionSlot(); return; }
        if (_parent.NativeState is { } native ? (native[0x5a] & 0x80) == 0 : !_parent.Visible)
        {
            slot[0x5a] &= 0x7f; Visible = false; return;
        }
        slot[0x5a] = 0x80;
        _z = _parent.NativeState is { } source ? unchecked((sbyte)source[0x4f]) : (int)MathF.Floor(_parent.ScriptDrawOffset.Y);
        slot.SetPositionHighBytes(_parent.Position.Floor() + new Vector2(0, -12), _z);
        Position = slot.Position.Floor(); Visible = true; QueueRedraw();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) UpdateFrame(default, spawns);
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public override void _Draw()
    {
        if (!Finished && Visible)
            DrawTexture(_texture, _frameOffset + _parent.SourceOamWrapOffset + new Vector2(0, _z) + TransitionDrawOffset);
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}
