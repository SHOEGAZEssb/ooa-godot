
namespace Oracles;

/// <summary>PART_SUBTERROR_DIRT $32.</summary>
internal sealed partial class SubterrorDirtEffect : FixedEffectNode2D
{
    private EnemyAnimationPlayer _animation = null!;
    private Action<int> _playSound = null!;
    private bool _initialized;

    internal override bool Finished { get; private protected set; }
    internal Texture2D CurrentAnimationTexture => _animation.CurrentTexture;
    internal int NativeState => _initialized ? 1 : 0;
    internal int NativeAnimationCounter => _animation.RemainingUpdates;
    internal int NativeAnimationParameter => _animation.CurrentParameter;
    internal int NativeRenderOamFlags =>
        (PartGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0x32) & 0xf8) | _animation.BasePalette;

    internal void Initialize(
        Vector2 position,
        DungeonInteractionVisual visual,
        IReadOnlyDictionary<int, Color[]> paletteOverrides,
        Action<int> playSound)
    {
        AssetRoot = visual.AssetRoot;
        if (visual.Key != "subterror-dirt" || visual.Animations.Length != 1)
        {
            throw new InvalidOperationException(
                "PART_SUBTERROR_DIRT requires its imported one-animation visual.");
        }
        Position = position;
        _playSound = playSound;
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(
            EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),
            visual.Animations,
            visual.TileBase,
            visual.Palette,
            paletteOverrides: paletteOverrides,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        _animation.SetAnimation(0);
        QueueRedraw();
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;
        if (!_initialized)
        {
            _initialized = true;
            _playSound(SoundId.SndDig);
        }
        _animation.Advance();
        // partCode32 copies animParameter into Part.visible every update.
        ZIndex = ObjectDrawPriority.FromVisible(_animation.CurrentParameter);
        Visible = (_animation.CurrentParameter & 0x80) != 0;
        if (_animation.CurrentParameter == 0)
        {
            Finished = true;
            Visible = false;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            DrawTexture(
                _animation.CurrentTexture,
                _animation.CurrentOffset + TransitionDrawOffset);
        }
    }
}
