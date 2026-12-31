
namespace Oracles;

/// <summary>
/// Common PART_ENEMY_DESTROYED ($02) effect used when an enemy is defeated.
/// The room entity manager advances it on the same 60 Hz counter as enemies.
/// </summary>
public partial class EnemyDeathPuffEffect : TransitionOffsetNode2D
{

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, EnemyDeathPuffEffectDefinition> Definitions = new(System.StringComparer.Ordinal);
    static EnemyDeathPuffEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);

    private List<EnemyDeathPuffEffectFrameRecord> _animation = null!;
    private int[] _palettes = null!;
    private int _animationFrame;
    private int _animationCounter;
    private int _paletteIndex;

    public bool HighKnockback { get; private set; }
    public bool Finished { get; private set; }
    public int EnemyId { get; private set; } = -1;
    internal int ZHigh { get; private set; }
    // partCode02 selects state 1 on its first physical PART visit.
    internal int NativeState => ElapsedFrames == 0 ? 0 : 1;
    internal int NativeAnimationCounter => NativeState == 0 ? 0 : _animationCounter;
    internal int AnimationFrame => Math.Min(_animationFrame, _animation.Count - 1);
    internal int DurationFrames { get; private set; }
    internal int ElapsedFrames { get; private set; }
    internal int CurrentPalette => _palettes[_paletteIndex];

    internal void Initialize(string assetRoot,
        Vector2 position,
        bool highKnockback = false,
        int enemyId = -1,
        int zHigh = 0)
    {
        AssetRoot = assetRoot;
        EnemyDeathPuffEffectDefinition definition = Definitions.GetOrAdd(AssetRoot, LoadDefinition);
        // enemyCreateDeathPuff uses objectCopyPosition: only YH/XH/ZH
        // reach the cleared PART slot, never the enemy's fractional bytes.
        Position = OracleObjectMath.ToPixelPosition(position);
        HighKnockback = highKnockback;
        EnemyId = enemyId;
        ZHigh = zHigh;
        _palettes = definition.Palettes;
        _animation = highKnockback
            ? definition.HighKnockbackAnimation
            : definition.NormalAnimation;
        _animationFrame = 0;
        _animationCounter = _animation[0].Duration;
        _paletteIndex = 0;
        DurationFrames = 0;
        foreach (EnemyDeathPuffEffectFrameRecord frame in _animation)
            DurationFrames += frame.Duration;
        QueueRedraw();
    }

    internal void UpdateFrame(int globalFrameCounter)
    {
        if (Finished)
            return;

        ElapsedFrames++;
        _animationCounter--;
        if (_animationCounter == 0)
        {
            _animationFrame++;
            if (_animationFrame >= _animation.Count)
            {
                Finished = true;
                Visible = false;
                return;
            }
            _animationCounter = _animation[_animationFrame].Duration;
        }

        // partCode02 toggles bit 0 of Part.oamFlags on even values of
        // wFrameCounter, alternating standard sprite palettes $02 and $03.
        if ((globalFrameCounter & 1) == 0)
            _paletteIndex ^= 1;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Finished || _animation.Count == 0)
            return;
        DrawTexture(
            _animation[_animationFrame].PaletteTextures[_paletteIndex],
            new Vector2(-16, -16 + ZHigh) + TransitionDrawOffset);
    }

    private static EnemyDeathPuffEffectDefinition LoadDefinition(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "effects/enemy_death_puff.tsv",
            new GeneratedTableSchema(
                "enemy death puff",
                GeneratedTableKeySemantics.Ordered,
                [
                    "tile-base", "palette-a", "palette-b", "normal-animation",
                    "high-knockback-animation"
                ],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        int tileBase = row.UnsignedDecimal(0);
        int paletteA = row.UnsignedDecimal(1);
        int paletteB = row.UnsignedDecimal(2);

        Image source = OracleGraphicsCache.LoadImage(
            assetRoot + "gfx/spr_common_sprites.png");

        int[] palettes = { paletteA, paletteB };
        List<EnemyDeathPuffEffectFrameRecord> normal = BuildAnimation(
            source, row.RequiredString(3), tileBase, palettes);
        List<EnemyDeathPuffEffectFrameRecord> highKnockback = BuildAnimation(
            source, row.RequiredString(4), tileBase, palettes);
        if (normal.Count == 0 || highKnockback.Count == 0)
            throw new InvalidOperationException("PART_ENEMY_DESTROYED has no animation frames.");
        return new EnemyDeathPuffEffectDefinition(palettes, normal, highKnockback);
    }

    private static List<EnemyDeathPuffEffectFrameRecord> BuildAnimation(
        Image source,
        string encodedAnimation,
        int tileBase,
        int[] palettes)
    {
        var animation = new List<EnemyDeathPuffEffectFrameRecord>();
        foreach (AnimationFrameDefinition frame in
            OracleGraphicsCache.GetAnimationDefinition(encodedAnimation).Frames)
        {
            var textures = new Texture2D[palettes.Length];
            for (int palette = 0; palette < palettes.Length; palette++)
            {
                textures[palette] = OracleOamCompositor.BuildOamTexture(
                    source, frame.EncodedOam, tileBase, palettes[palette]);
            }
            animation.Add(new EnemyDeathPuffEffectFrameRecord(textures, frame.Duration));
        }
        return animation;
    }
}

internal sealed record EnemyDeathPuffEffectFrameRecord(Texture2D[] PaletteTextures, int Duration);

internal sealed record EnemyDeathPuffEffectDefinition(int[] Palettes, List<EnemyDeathPuffEffectFrameRecord> NormalAnimation, List<EnemyDeathPuffEffectFrameRecord> HighKnockbackAnimation);
