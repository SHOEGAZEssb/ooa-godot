
namespace Oracles;

/// <summary>
/// Terminal INTERAC_SPARKLE variants. Initialization is a setup-only update;
/// subsequent updates delete on parameter $ff before advancing animation.
/// </summary>
internal sealed partial class InteractionSparkleEffect : FixedEffectNode2D
{
    private EnemyAnimationPlayer _animation = null!;
    private bool _initialized;
    private int _speedY;
    private int _yFixed;

    internal override bool Finished { get; private protected set; }
    internal int ElapsedUpdates { get; private set; }
    internal int SourceAngle { get; private set; }
    internal int Subid {get;private set;}
    internal Texture2D CurrentTexture => _animation.CurrentTexture;
    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationParameter => _initialized ? _animation.CurrentParameter : 0;
    internal int NativeState => _initialized ? 1 : 0;
    internal int NativeAnimationCounter => _initialized ? _animation.RemainingUpdates : 0;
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
        InteractionSparkleVisual visual, int subid = 0, int speedY = 0, int zHigh = 0)
    {
        AssetRoot = visual.AssetRoot;
        Position = position;
        _yFixed=(int)(position.Y*256);_speedY=speedY;
        ZHigh = unchecked((sbyte)zHigh);
        SourceAngle = sourceAngle;
        Subid=subid;
        if(subid is not(0 or 1 or 2 or 5 or 9))throw new System.NotSupportedException($"sparkle.s: INTERAC $84:${subid:x2} is not represented by the stationary native sparkle.");
        _animation = new EnemyAnimationPlayer(this, 1);
        _animation.Load(
            OracleGraphicsCache.LoadImage(
                visual.AssetRoot + $"gfx/{visual.Sprite}.png"),
            [visual.Animation],
            visual.TileBase,
            visual.Palette, sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        _animation.SetAnimation(0);
        Visible = false;
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;

        ElapsedUpdates++;
        if (!_initialized)
        {
            _initialized = true;
            Visible = true;
            QueueRedraw();
            return;
        }
        if(_speedY!=0){_yFixed=(_yFixed+_speedY)&0xffff;Position=new(Position.X,_yFixed>>8);}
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
                _animation.CurrentOffset + new Vector2(0, ZHigh) + (_speedY==0?TransitionDrawOffset:SourceOamDrawOffset));
        }
    }
}

internal readonly record struct InteractionSparkleVisual(
    string AssetRoot, string Sprite,
    int TileBase,
    int Palette,
    string Animation, bool SourceGrayscaleInverted = true);

internal sealed record InteractionSparkleSpawn(
    Vector2 Position, int SourceAngle, InteractionSparkleVisual Visual, int Subid = 0, int ZHigh = 0) : RoomEntitySpawn;
