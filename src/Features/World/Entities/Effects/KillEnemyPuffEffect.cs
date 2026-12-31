
namespace Oracles;

/// <summary>
/// INTERAC_KILLENEMYPUFF ($08), used before Zol and Bari split.
/// Unlike PART_ENEMY_DESTROYED, this effect never resolves an item drop.
/// </summary>
public partial class KillEnemyPuffEffect : TransitionOffsetNode2D
{

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<KillEnemyPuffEffectFrameRecord>> Definitions = new(System.StringComparer.Ordinal);
    static KillEnemyPuffEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);
    private List<KillEnemyPuffEffectFrameRecord> _animation = null!;
    private int _animationFrame;
    private int _animationCounter;
    private Action _initializeSound = static () => { };
    internal bool Initialized { get; private set; }
    internal int ZHigh { get; private set; }
    internal int? NativeAnimationCounter => !Initialized ? 0
        : _animationFrame < _animation.Count ? _animationCounter : null;
    internal int NativeVisibleFlags => Visible ? 0x80 : 0;

    internal int AnimationFrame => Math.Min(_animationFrame, _animation.Count - 1);
    internal int AnimationParameter => !Initialized ? 0
        : _animationFrame >= _animation.Count ? 0xff : _animation[AnimationFrame].Parameter;

    public bool Finished { get; private set; }
    internal int ElapsedFrames { get; private set; }
    internal int DurationFrames { get; private set; }
    internal int NativeRenderOamFlags => _animation[AnimationFrame].NativeOamFlags;

    internal void Initialize(string assetRoot, Vector2 position, Action initializeSound, int zHigh = 0)
    {
        AssetRoot = assetRoot;
        // objectCreateInteraction copies coordinate high bytes, not the
        // source actor's fixed-point fractions.
        Position = new Vector2(OracleObjectPosition.HighByte(position.X), OracleObjectPosition.HighByte(position.Y));
        ZHigh = unchecked((sbyte)zHigh);
        _initializeSound = initializeSound;
        Visible = false;
        _animation = Definitions.GetOrAdd(AssetRoot, LoadDefinition);
        _animationFrame = 0;
        _animationCounter = _animation[0].Duration;
        DurationFrames = 2; // State0 plus the state1 terminal-parameter check.
        foreach (KillEnemyPuffEffectFrameRecord frame in _animation)
            DurationFrames += frame.Duration;
        QueueRedraw();
    }

    internal void UpdateFrame()
    {
        if (Finished)
            return;

        ElapsedFrames++;
        if (!Initialized)
        {
            Initialized = true;
            Visible = true;
            _initializeSound();
            return;
        }
        // interactionAnimation5a122's final $ff is tested before animating.
        if (_animationFrame >= _animation.Count)
        {
            Finished = true;
            Visible = false;
            return;
        }
        _animationCounter--;
        if (_animationCounter <= 0)
        {
            _animationFrame++;
            if (_animationFrame >= _animation.Count)
            {
                return;
            }
            _animationCounter = _animation[_animationFrame].Duration;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Finished && _animation.Count > 0)
        {
            DrawTexture(
                _animation[AnimationFrame].Texture,
                new Vector2(-16, -16 + ZHigh) + TransitionDrawOffset);
        }
    }

    private static List<KillEnemyPuffEffectFrameRecord> LoadDefinition(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "effects/kill_enemy_puff.tsv",
            new GeneratedTableSchema(
                "kill-enemy puff",
                GeneratedTableKeySemantics.Ordered,
                ["tile-base", "palette", "animation"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        int tileBase = row.UnsignedDecimal(0);
        int palette = row.UnsignedDecimal(1);

        Image source = OracleGraphicsCache.LoadImage(
            assetRoot + "gfx/spr_common_sprites.png");

        var animation = new List<KillEnemyPuffEffectFrameRecord>();
        foreach (AnimationFrameDefinition frame in
            OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(2)).Frames)
        {
            animation.Add(new KillEnemyPuffEffectFrameRecord(
                OracleOamCompositor.BuildOamTexture(
                    source, frame.EncodedOam, tileBase, palette),
                frame.Duration, frame.Parameter, 8 | palette)); // interactionData $08 selects common bank 1.
        }
        if (animation.Count == 0)
            throw new InvalidOperationException("INTERAC_KILLENEMYPUFF has no frames.");
        return animation;
    }
}

internal sealed record KillEnemyPuffEffectFrameRecord(Texture2D Texture, int Duration, int Parameter, int NativeOamFlags);
