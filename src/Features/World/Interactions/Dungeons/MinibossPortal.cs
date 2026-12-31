
namespace Oracles;

internal sealed partial class MinibossPortal : TransitionOffsetNode2D
{
    private EnemyAnimationPlayer _animation = null!;

    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationCounter => _animation.RemainingUpdates;
    internal int AnimationParameter => _animation.CurrentParameter;
    internal int NativeVisibleFlags { get; private set; }
    internal int NativeRenderOamFlags => (InteractionGraphicsHeaders.For(AssetRoot)
        .GetInitialOamFlags(InteractionId.MinibossPortal,0) & 0xf8) | _animation.BasePalette;

    internal void ShowNativePortal()
    {
        NativeVisibleFlags = 0x83;
        ZIndex = ObjectDrawPriority.FromVisible(NativeVisibleFlags);
        Visible = (NativeVisibleFlags & 0x80) != 0;
    }

    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    internal void Initialize(DungeonEntranceInteractionDatabase data)
    {
        AssetRoot = data.AssetRoot;
        Name = "MinibossPortal";
        int packed = data.PortalPosition;
        Position = new Vector2(
            (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packed >> 4) * OracleRoomData.MetatileSize + 8);
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Visible = false;

        DungeonEntranceInteractionDatabaseVisualRecord visual = data.PortalVisual;
        Image image = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{visual.Sprite}.png");
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(
            image, new[] { visual.Animation }, visual.TileBase, visual.Palette);
        _animation.SetAnimation(0);
    }

    internal void AdvanceAnimation() => _animation.Advance();

    public override void _Draw()
    {
        if (Visible && _animation is not null && _animation.HasFrames)
        {
            DrawTexture(
                _animation.CurrentTexture,
                new Vector2(-16, -16) + TransitionDrawOffset);
        }
    }
}
