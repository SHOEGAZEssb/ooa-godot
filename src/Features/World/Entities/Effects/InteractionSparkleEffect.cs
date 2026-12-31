
namespace Oracles;

/// <summary>
/// Terminal INTERAC_SPARKLE variants. Initialization is a setup-only update;
/// subsequent updates delete on parameter $ff before advancing animation.
/// </summary>
internal sealed partial class InteractionSparkleEffect : FixedEffectNode2D
{
    private EnemyAnimationPlayer _animation = null!;
    private bool _initialized;
    private int _speedX, _speedY;
    private int _xFixed, _yFixed;

    internal override bool Finished { get; private protected set; }
    internal int ElapsedUpdates { get; private set; }
    internal int SourceAngle { get; private set; }
    internal int NativeVar03 { get; private set; }
    internal int Subid {get;private set;}
    internal Texture2D CurrentTexture => _animation.CurrentTexture;
    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationParameter => _initialized ? _animation.CurrentParameter : 0;
    internal int NativeState => _initialized ? 1 : 0;
    internal int NativeAnimationCounter => _initialized ? _animation.RemainingUpdates : 0;
    // Source terminal sparkle entries use palette-only flags; the actual
    // imported base palette is consumed by the animation renderer.
    internal int? NativeOamFlags => _initialized ? _animation.BasePalette : null;
    internal int NativeTileOffset { get; private set; }
    internal int NativeSpeedY => _speedY;
    internal int NativeSpeedX => _speedX;
    internal int? NativeAnimationPointer => _initialized ? _animation.NativeAnimationPointer : null;
    internal Vector2 PrecisePosition => new(_xFixed / 256f, _yFixed / 256f);
    internal int ZHigh { get; private set; }
    internal int NativeVisibleFlags => _initialized ? (Visible ? 0x80 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex) : 0;
    internal Vector2 RenderedTextureOrigin =>
        Position + _animation.CurrentOffset;
    internal Vector2 TextureSize => _animation.CurrentTexture.GetSize();
    internal ulong TexturePixelHash => OracleGraphicsCache.PixelHash(
        _animation.CurrentTexture.GetImage());

    internal void Initialize(
        Vector2 position,
        int sourceAngle,
        InteractionSparkleVisual visual, int subid = 0, int speedY = 0, int zHigh = 0, int speedX = 0, int? nativeVar03 = null)
    {
        AssetRoot = visual.AssetRoot;
        NativeTileOffset = visual.TileBase;
        Position = position;
        _xFixed = (int)(position.X * 256); _speedX = speedX;
        _yFixed = (int)(position.Y * 256); _speedY = speedY;
        ZHigh = unchecked((sbyte)zHigh);
        SourceAngle = sourceAngle;
        NativeVar03 = nativeVar03 ?? sourceAngle;
        Subid=subid;
        if (subid is not (0 or 1 or 2 or 5 or 9))
            throw new System.NotSupportedException($"sparkle.s: INTERAC $84:${subid:x2} is not represented by the terminal native sparkle.");
        if (subid != 2 && (speedX != 0 || speedY != 0))
            throw new System.ArgumentException("Only the represented moving sparkle $84:02 accepts component velocity.");
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(
            OracleGraphicsCache.LoadImage(
                visual.AssetRoot + $"gfx/{visual.Sprite}.png"),
            [visual.Animation],
            NativeTileOffset,
            visual.Palette, sourceGrayscaleInverted: visual.SourceGrayscaleInverted,
            animationNativeCursors: subid is 1 or 2 ? LoadNativeCursors(visual, subid) : null);
        _animation.SetAnimation(0);
        Visible = false;
    }

    private static int[][] LoadNativeCursors(InteractionSparkleVisual visual, int subid)
    {
        var row = GeneratedTable.Load(visual.AssetRoot + "objects/terminal_sparkle_animation_cursors.tsv",
            new("Terminal sparkle source cursors", GeneratedTableKeySemantics.Unique,
                ["subid", "animation", "cursors"], ["subid"], headerRequired: true))
            .Rows.Single(entry => entry.HexByte(0) == subid);
        return [EnemyAnimationPlayer.LoadTerminalNativeCursors(row, visual.Animation)];
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;

        ElapsedUpdates++;
        if (!_initialized)
        {
            _initialized = true;
            // Seasons sparkle $84:02 initializes a signed component speed
            // in state zero. Ages uses the caller's retained component.
            if (Subid == 2 && OracleAssetPack.GameFor(AssetRoot) == OracleGame.Seasons)
                _speedY = -0x80;
            Visible = true;
            QueueRedraw();
            return;
        }
        // objectApplyComponentSpeed adds the actual signed 8.8 words to
        // both coordinates before terminal animation dispatch.
        if (_speedX != 0 || _speedY != 0)
        {
            _xFixed = (_xFixed + _speedX) & 0xffff;
            _yFixed = (_yFixed + _speedY) & 0xffff;
            Position = new(_xFixed >> 8, _yFixed >> 8);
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
                _animation.CurrentOffset + new Vector2(0, ZHigh) + (_speedX == 0 && _speedY == 0 ? TransitionDrawOffset : SourceOamDrawOffset));
        }
    }
}

internal readonly record struct InteractionSparkleVisual(
    string AssetRoot, string Sprite,
    int TileBase,
    int Palette,
    string Animation, bool SourceGrayscaleInverted = true);

internal sealed record InteractionSparkleSpawn(
    Vector2 Position, int SourceAngle, InteractionSparkleVisual Visual, int Subid = 0, int ZHigh = 0,
    int SpeedX = 0, int SpeedY = 0) : RoomEntitySpawn;
