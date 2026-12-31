
namespace Oracles;

/// <summary>
/// INTERAC_TREASURE $60 spawn mode $03. The displayed object comes from the
/// treasure record's graphic byte and the interaction graphics/OAM tables,
/// which are distinct from the inventory-button display tables.
/// </summary>
public partial class ChestTreasureEffect : TransitionOffsetNode2D
{
    public const int RiseFrames = 32;

    private Texture2D _texture = null!;
    private Vector2 _textureOffset;
    private Vector2 _start;
    private double _frames;

    private Vector2? _heldPosition;
    public bool Finished => _heldPosition.HasValue || _frames >= RiseFrames;
    internal int VisualGraphic { get; private set; }
    private int _renderPalette;
    internal int NativeRenderOamFlags =>
        (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(InteractionId.Treasure,VisualGraphic)&0xf8) | _renderPalette;
    internal Vector2 PrecisePosition => _heldPosition ?? (_start - Vector2.Down * (float)(_frames / 4.0));
    internal void PresentHeldReward(Vector2 position)
    {
        _heldPosition = position;
        Position = position;
        Visible = true;
        QueueRedraw();
    }
    internal int RemainingUpdates => RiseFrames - (int)_frames;
    internal Texture2D RewardTexture => _texture;

    public void Initialize(
        Vector2 position,
        TreasureObjectVisualRecord visual)
    {
        AssetRoot = visual.AssetRoot;
        _start = position;
        Position = position;
        VisualGraphic = visual.Graphic;
        _renderPalette = visual.Palette;

        Image source = OracleGraphicsCache.LoadImage(
            visual.AssetRoot + $"gfx/{visual.Sprite}.png");
        AnimationDefinition definition =
            OracleGraphicsCache.GetAnimationDefinition(visual.Animation);
        if (definition.Frames.Length == 0)
        {
            throw new System.InvalidOperationException(
                $"Treasure graphic ${visual.Graphic:x2} has no animation frames.");
        }
        (_texture, _textureOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            source,
            definition.Frames[0].EncodedOam,
            visual.TileBase,
            visual.Palette,
            paletteOverride: null,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        QueueRedraw();
    }

    public void Advance(double delta)
    {
        _frames = Mathf.Min((float)(_frames + delta * FixedUpdateClock.UpdatesPerSecond), RiseFrames);
        // SPEED_40 is one quarter-pixel per frame. Rendering uses the integer
        // object coordinate, so the sprite rises one pixel every four frames.
        Position = new Vector2(_start.X,Mathf.Floor(_start.Y - (float)_frames / 4.0f));
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawTexture(_texture, _textureOffset + TransitionDrawOffset);
    }
}
