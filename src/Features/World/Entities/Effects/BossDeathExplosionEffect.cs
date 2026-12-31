
namespace Oracles;

/// <summary>
/// PART_BOSS_DEATH_EXPLOSION ($04). Unlike an ordinary death puff, this part
/// retains one live enemy count until its terminal animation parameter.
/// </summary>
public partial class BossDeathExplosionEffect : TransitionOffsetNode2D
{

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<BossDeathExplosionEffectFrameRecord>> Definitions = new(System.StringComparer.Ordinal);
    static BossDeathExplosionEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);
    private List<BossDeathExplosionEffectFrameRecord> _animation = null!;
    private Action<int> _playSound = null!;
    private int _frame;
    private int _counter;
    private bool _initialized;
    private bool _terminalFrameReached;

    public bool Finished { get; private set; }
    internal int BossId { get; private set; }
    internal int NativeSubid {get;private set;}
    internal int AnimationParameter=>_terminalFrameReached?255:_animation[_frame].Parameter;
    internal int ZHigh { get; private set; }
    internal int AnimationDuration { get; private set; }
    internal int NativeRenderVisibleFlags => (Visible ? 0x80 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal int NativeRenderOamFlags => (PartGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0x04) & 0xf8) |
        _animation[_frame].BasePalette;
    internal Vector2 CurrentTextureSize => _animation[_frame].Texture.GetSize();
    internal Vector2 CurrentDrawOffset => _animation[_frame].Offset;

    internal void Initialize(string assetRoot, Vector2 position, int bossId, Action<int> playSound, int zHigh = 0,int? nativeSubid=null)
    {
        AssetRoot = assetRoot;
        Position = position;
        Visible = false;
        ZHigh = (sbyte)(byte)zHigh;
        BossId = bossId;
        NativeSubid=nativeSubid??(bossId==0?0:1);
        _playSound = playSound;
        _animation = Definitions.GetOrAdd(AssetRoot, LoadDefinition);
        _counter = _animation[0].Duration;
        foreach (BossDeathExplosionEffectFrameRecord frame in _animation)
            AnimationDuration += frame.Duration;
        QueueRedraw();
    }

    internal void UpdateFrame()
    {
        if (Finished)
            return;
        if (!_initialized)
        {
            _initialized = true;
            ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
            Visible = true; // partCode04 state0: objectSetVisible80.
            if (NativeSubid != 0)
                _playSound(SoundId.SndBigExplosion);
            return;
        }
        if (_terminalFrameReached)
        {
            Finished = true;
            Visible = false;
            return;
        }
        if (--_counter != 0)
            return;
        _frame++;
        if (_frame >= _animation.Count)
        {
            // the source terminal record reuses offset $18 with parameter
            // $ff. It remains visible until state 1 observes that parameter
            // on the following object update.
            _frame = _animation.Count - 1;
            _terminalFrameReached = true;
        }
        else
        {
            _counter = _animation[_frame].Duration;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            DrawTexture(
                _animation[_frame].Texture,
                _animation[_frame].Offset + Vector2.Down * ZHigh + TransitionDrawOffset);
        }
    }

    private static List<BossDeathExplosionEffectFrameRecord> LoadDefinition(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "effects/boss_death_explosion.tsv",
            new GeneratedTableSchema(
                "boss death explosion",
                GeneratedTableKeySemantics.Ordered,
                ["tile-base", "palette", "animation"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        int tileBase = row.UnsignedDecimal(0);
        int palette = row.UnsignedDecimal(1);
        Image source = OracleGraphicsCache.LoadImage(
            assetRoot + "gfx/spr_common_sprites.png");
        var animation = new List<BossDeathExplosionEffectFrameRecord>();
        foreach (AnimationFrameDefinition frame in
            OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(2)).Frames)
        {
            (Texture2D texture, Vector2 offset) =
                OracleOamCompositor.BuildPositionedOamTexture(
                    source, frame.EncodedOam, tileBase, palette,
                    paletteOverride: null, sourceGrayscaleInverted: true);
            animation.Add(new BossDeathExplosionEffectFrameRecord(
                texture,
                offset,
                frame.Duration,frame.Parameter,palette));
        }
        if (animation.Count != 13)
        {
            throw new InvalidOperationException(
                $"PART_BOSS_DEATH_EXPLOSION expected 13 frames, got {animation.Count}.");
        }
        return animation;
    }
}

internal sealed record BossDeathExplosionEffectFrameRecord(
    Texture2D Texture,
    Vector2 Offset,
    int Duration,int Parameter,int BasePalette);
