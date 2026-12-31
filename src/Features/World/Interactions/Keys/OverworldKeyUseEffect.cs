
namespace Oracles;

/// <summary>
/// INTERAC_OVERWORLD_KEY_SPRITE $18. The named key rises until its vertical
/// speed reaches the apex, remains at that height for $3c updates, then
/// disappears. Unlike the dungeon-key sprite, it requests no extra sound.
/// </summary>
internal partial class OverworldKeyUseEffect : FixedEffectNode2D
{
    private Texture2D _texture = null!;
    private Vector2 _textureOffset;
    private int _basePalette;
    internal int NativeRenderOamFlags =>
        (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(InteractionId.OverworldKeySprite,SubId) & 0xf8) | _basePalette;
    private int _initialSpeedZ;
    private int _gravity;
    private int _holdFrames;
    private int _state;
    private int _counter;
    private int _zFixed;
    private int _speedZ;

    internal override bool Finished { get; private protected set; }
    internal int SubId { get; private set; }
    internal int State => _state;
    internal int Counter => _counter;
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;

    internal void Initialize(
        Vector2 position,
        OverworldKeyholeDatabaseRecord visual,
        ConstantsRecord constants)
    {
        AssetRoot = visual.AssetRoot;
        SubId = visual.SubId;
        _basePalette = visual.Palette;
        Position = position;
        Image source = OracleGraphicsCache.LoadImage(
            visual.AssetRoot + $"gfx/{visual.Sprite}.png");
        AnimationDefinition definition =
            OracleGraphicsCache.GetAnimationDefinition(visual.Animation);
        if (visual.SubId != visual.Treasure - constants.FirstKey ||
            definition.Frames.Length == 0)
        {
            throw new InvalidOperationException(
                "INTERAC_OVERWORLD_KEY_SPRITE visual no longer matches its named key.");
        }
        (_texture, _textureOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            source,
            definition.Frames[0].EncodedOam,
            visual.TileBase,
            _basePalette,
            paletteOverride: null,
            sourceGrayscaleInverted: true);
        _initialSpeedZ = constants.InitialSpeedZ;
        _gravity = constants.Gravity;
        _holdFrames = constants.HoldFrames;
        _state = 0;
        _counter = 0;
        _zFixed = 0;
        _speedZ = 0;
        Finished = false;
        Visible = false; // fresh allocation has not run state0 graphics yet.
        QueueRedraw();
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;

        switch (_state)
        {
            case 0:
                // state 0 initializes speed/graphics and returns without
                // applying vertical motion.
                _state = 1;
                _speedZ = _initialSpeedZ;
                Visible = true;
                return;
            case 1:
                OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _gravity);
                QueueRedraw();
                if (_speedZ < 0)
                    return;
                _counter = _holdFrames;
                _state = 2;
                return;
            case 2:
                _counter--;
                if (_counter != 0)
                    return;
                Finished = true;
                Visible = false;
                return;
            default:
                throw new InvalidOperationException(
                    $"Invalid INTERAC_OVERWORLD_KEY_SPRITE state {_state}.");
        }
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            DrawTexture(
                _texture,
                _textureOffset + new Vector2(0, _zFixed >> 8) + TransitionDrawOffset);
        }
    }
}
