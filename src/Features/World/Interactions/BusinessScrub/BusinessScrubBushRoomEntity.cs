
namespace Oracles;

// businessScrub.s:$ce:$80 is a separate always-update drawable. It
// copies its parent's native position and draw byte only on its own
// eligible state1 visit, and retains them throughout source scrolling.
internal sealed class BusinessScrubBushRoomEntity
    : IRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity,
        IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity, INativeInteractionRoomEntity
{
    private readonly BusinessScrubRoomEntity _parent;
    internal BusinessScrubBushPresentation Bush { get; }
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => Bush;
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    private NativeInteractionState? _slot;
    public bool NativeInitializationPending { get; private set; } = true;
    internal int NativeState => NativeInitializationPending ? 0 : 1;
    internal int? NativeVisibleFlags => NativeInitializationPending ? null : Bush.NativeDrawFlags;
    internal int NativeRenderOamFlags => _parent.BushRenderOamFlags;

    internal BusinessScrubBushRoomEntity(BusinessScrubRoomEntity parent, Texture2D texture)
    {
        _parent = parent;
        Bush = new(parent.Npc.AssetRoot, texture,OracleObjectMath.ToPixelPosition(parent.Npc.Position));
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(_parent.NativeMemory, slot);
        _slot[0x40] = 1;
        _slot[0x41] = InteractionId.BusinessScrub;
        _slot[0x42] = 0x80;
        _slot[0x58] = _parent.NativePage;
        _slot.Position = Bush.Position;
    }
    public void ReleaseNativeInteractionSlot()
    {
        _slot?.Clear();
        _slot = null;
    }
    private void InitializeNative()
    {
        if (!NativeInitializationPending) return;
        NativeInitializationPending = false;
        var slot = _slot ?? throw new InvalidOperationException("Business Scrub bush has no physical state0 owner.");
        slot[0x40] |= 0x80;
        slot[0x5a] = 0x80;
        Bush.PublishDrawFlags(0x80);
    }
    public void SetTransitionDrawOffset(Vector2 offset) => Bush.SetTransitionDrawOffset(offset);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) { InitializeNative(); return; }
        if ((_parent.NativeMemory.ReadField("wScrollMode") & 0x0e) != 0) return;
        // The native handler copies the actual parent's visibility (including
        // terrain and priority bits) and updates only its Y high byte.
        Bush.Position = new(Bush.Position.X, _parent.BushLogicalPosition.Y);
        if (_slot is { } slot)
        {
            slot[0x4b] = OracleObjectPosition.HighByte(Bush.Position.Y);
            if (_parent.Npc.NativeDrawFlags is int flags)
            {
                slot[0x5a] = flags;
                Bush.PublishDrawFlags(flags);
            }
        }
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNative();
        return Bush.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}

internal sealed partial class BusinessScrubBushPresentation : TransitionOffsetNode2D
{
    internal Texture2D Texture { get; }
    internal int NativeDrawFlags { get; private set; }

    internal BusinessScrubBushPresentation(string root, Texture2D texture, Vector2 position)
    {
        Name = "BusinessScrubBush";
        AssetRoot = root;
        Texture = texture;
        Position = position;
        Visible = false;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
    }
    internal void PublishDrawFlags(int flags)
    {
        NativeDrawFlags = flags;
        Visible = (flags & 0x80) != 0;
        ZIndex = ObjectDrawPriority.FromVisible(flags);
        QueueRedraw();
    }
    internal override void ClearNativeScrollVisibility() => PublishDrawFlags(0);
    public override void _Draw()
    {
        if (Visible) DrawTexture(Texture, -Texture.GetSize()/2f + SourceOamDrawOffset);
    }
}
