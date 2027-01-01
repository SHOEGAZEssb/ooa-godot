
namespace Oracles;

internal sealed partial class MinibossPortal : TransitionOffsetNode2D
{
    private EnemyAnimationPlayer _animation = null!;

    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationCounter => _animation.RemainingUpdates;
    internal int AnimationParameter => _animation.CurrentParameter;
    // fixed source draw bucket; scroll rejection clears the same local visibility.
    internal int NativeVisibleFlags => Visible ? 0x83 : 0;
    internal int NativeRenderOamFlags => InteractionGraphicsHeaders.For(AssetRoot).GetRenderOamFlags(InteractionId.MinibossPortal,0, _animation.BasePalette);

    internal void ShowNativePortal()
    {
        ZIndex = ObjectDrawPriority.FromVisible(0x83);
        Visible = true;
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
