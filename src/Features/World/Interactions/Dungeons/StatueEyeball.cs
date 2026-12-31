
namespace Oracles;

internal sealed partial class StatueEyeball : TransitionOffsetNode2D
{
    private EnemyAnimationPlayer _animation = null!;
    private DungeonEntranceInteractionDatabase _data = null!;
    private bool _initialized;
    private int _direction = 4;

    internal int Direction => _direction;
    internal int AnimationIndex => _animation.AnimationIndex;
    internal bool Initialized => _initialized;
    internal int NativeAnimationCounter => _initialized ? _animation.RemainingUpdates : 0;
    internal int NativeAnimationParameter => _initialized ? _animation.CurrentParameter : 0;
    private byte _nativeOamFlags;
    internal int? NativePalette => _initialized ? _nativeOamFlags : null;
    internal int NativeTileOffset => _data.EyeVisuals[0].TileBase;
    internal byte NativeVisibleFlags { get; private set; }
    // Both the ordinary pupil and eye-puzzle pupil use interactionInitGraphics
    // with the same imported $e2 header, also used by ENEMY_SPIKED_BEETLE.
    internal byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.StatueEyeball, 0) : null;
    internal ulong PixelHash => _animation is not null && _animation.HasFrames
        ? OracleGraphicsCache.PixelHash(_animation.CurrentTexture.GetImage())
        : 0;

    internal void Initialize(
        Vector2 position,
        DungeonEntranceInteractionDatabase data)
    {
        AssetRoot = data.AssetRoot;
        Name = "StatueEyeball";
        Position = position;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Visible = false;
        _data = data;
        _animation = new EnemyAnimationPlayer(this, data.EyeVisuals.Count);
        var animations = new string[data.EyeVisuals.Count];
        for (int index = 0; index < data.EyeVisuals.Count; index++)
            animations[index] = data.EyeVisuals[index].Animation;
        DungeonEntranceInteractionDatabaseVisualRecord visual = data.EyeVisuals[0];
        Image image = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{visual.Sprite}.png");
        _animation.Load(image, animations, NativeTileOffset, visual.Palette);
        _animation.SetAnimation(4);
        QueueRedraw();
    }

    internal void UpdateFrame(Player player)
    {
        if (!_initialized)
        {
            PrepareForScreenTransition();
            return;
        }

        Vector2 tileCenter = new(
            Mathf.Floor(Position.X / OracleRoomData.MetatileSize) *
                OracleRoomData.MetatileSize + 8,
            Mathf.Floor(Position.Y / OracleRoomData.MetatileSize) *
                OracleRoomData.MetatileSize + 8);
        int angle = OracleObjectMovement.Shared.RelativeAngle(
            tileCenter, player.Position);
        int low = angle & 0x07;
        if (low is not (0 or 1 or 7))
            angle = (angle & 0xfc) | 0x04;
        int direction = (angle >> 2) & 0x07;
        SetLookingDirection(direction);

        // subid $02 keeps interactionInitGraphics' default animation $04.
        // Direction is represented solely by moving that fixed eye around
        // the tile; selecting animations $00-$07 double-applies the OAM
        // offset and is only correct for subid $00.
    }

    internal void SetLookingDirection(int direction)
    {
        _direction = direction;
        DungeonEntranceInteractionDatabaseVisualRecord visual =
            _data.EyeVisuals[direction];
        Position = new Vector2(
            Mathf.Floor(Position.X / 16.0f) * 16.0f + visual.LowX,
            Mathf.Floor(Position.Y / 16.0f) * 16.0f + visual.LowY);
    }

    internal void PrepareForScreenTransition()
    {
        if (_initialized)
            return;
        _nativeOamFlags = InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(InteractionId.StatueEyeball, 0);
        _initialized = true;
        NativeVisibleFlags = 0x83;
        Visible = true;
        QueueRedraw();
    }

    internal override void ClearNativeScrollVisibility()
    {
        // The native draw rejection clears the entire visible byte;
        // subid $02's state one never restores it.
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    public override void _Draw()
    {
        if (_animation is not null && _animation.HasFrames)
        {
            DrawTexture(
                _animation.CurrentTexture,
                new Vector2(-16, -16) + TransitionDrawOffset);
        }
    }
}
