
namespace Oracles;

/// <summary>
/// INTERAC_EXPLOSION $56; var03 selects its fixed draw priority.
/// The creator supplies imported graphics; the shared handler owns lifetime.
/// </summary>
internal sealed partial class InteractionExplosionEffect : FixedEffectNode2D
{
    private EnemyAnimationPlayer _animation = null!;
    private Action<int> _playSound = null!;
    private int _zOffset;
    private bool _initialized;

    internal override bool Finished { get; private protected set; }
    internal int ElapsedUpdates { get; private set; }
    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationParameter => _animation.CurrentParameter;
    internal int AnimationCounter => _animation.RemainingUpdates;
    internal bool NativeInitialized => _initialized;
    internal int NativeVar03 { get; private set; }
    internal int NativeRenderOamFlags => InteractionGraphicsHeaders.For(AssetRoot).GetRenderOamFlags(0x56,0, _animation.BasePalette);
    internal int ConsumeParameter() => _animation.ConsumeParameter();
    internal int ZOffset => _zOffset;
    internal Vector2 ObjectScreenPosition =>
        Position + new Vector2(0, _zOffset);
    internal Vector2 RenderedTextureOrigin =>
        Position + _animation.CurrentOffset + new Vector2(0, _zOffset);
    internal Vector2 TextureSize => _animation.CurrentTexture.GetSize();
    internal Texture2D CurrentTexture => _animation.CurrentTexture;

    internal void Initialize(
        Vector2 position,
        int zOffset,
        InteractionExplosionVisual visual,
        Action<int> playSound,
        int var03)
    {
        AssetRoot = visual.AssetRoot;
        Position = position;
        NativeVar03 = var03;
        // The allocating subtype selects the actual fixed renderer priority.
        ZIndex = (NativeVar03 & 1) != 0
            ? ObjectDrawPriority.InFrontOfLinkZIndex : ObjectDrawPriority.BehindLinkZIndex;
        _zOffset = zOffset;
        _playSound = playSound;
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(
            OracleGraphicsCache.LoadImage(
                visual.AssetRoot + $"gfx/{visual.Sprite}.png"),
            [visual.Animation],
            visual.TileBase,
            visual.Palette);
        _animation.SetAnimation(0);
        QueueRedraw();
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;

        ElapsedUpdates++;
        if (!_initialized)
        {
            _initialized = true;
            _playSound(SoundId.SndExplosion);
            return;
        }
        if (_animation.CurrentParameter == 0xff)
        {
            Finished = true;
            Visible = false;
            return;
        }
        _animation.Advance();
    }

    public override void _Draw()
    {
        if (Visible && !Finished)
        {
            DrawTexture(
                _animation.CurrentTexture,
                _animation.CurrentOffset + new Vector2(0, _zOffset) +
                    TransitionDrawOffset);
        }
    }
}

internal sealed record InteractionExplosionSpawn(
    Vector2 Position,
    int ZOffset,
    InteractionExplosionVisual Visual,
    int Var03 = 1)
    : RoomEntitySpawn(UpdateThisFrame: true);

internal readonly record struct InteractionExplosionVisual(string AssetRoot, string Sprite, int TileBase, int Palette, string Animation);
