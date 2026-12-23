
namespace Oracles;

/// <summary>
/// Grass debris $00/$01 requests SND_CUTGRASS on setup. Eight four-update OAM frames precede one terminal
/// $ff update.
/// </summary>
internal partial class GrassDebrisEffect : StationaryDebrisEffect
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyDictionary<int, GrassDebrisDefinition>> Definitions = new(System.StringComparer.Ordinal);
    static GrassDebrisEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);

    private GrassDebrisDefinition _record = null!;
    private Func<int> _grassModifier = null!;
    private bool _underwater;
    internal int PaletteIndex { get; private set; }
    internal int NativeSubId => (Flickers ? 1 : 0) | (AlwaysUpdates ? 0 : 2);

    internal void Initialize(string assetRoot,
        Vector2 position,
        int interactionId = Oracles.InteractionId.GrassDebris,
        bool flickers = false,
        bool underwater = false,
        Action<int>? playSound = null,
        Func<int>? grassModifier = null)
    {
        var definitions = Definitions.GetOrAdd(assetRoot, LoadDefinitions);
        if (!definitions.TryGetValue(interactionId, out var record))
            throw new InvalidOperationException($"Unsupported grass-debris interaction ${interactionId:x2}.");
        _record = record;
        _underwater = underwater && interactionId == Oracles.InteractionId.GrassDebris &&
            OracleAssetPack.GameFor(assetRoot) == OracleGame.Ages;
        PaletteIndex = _underwater ? 6 : 0;
        _grassModifier = grassModifier ?? (static () => 0);
        // subid bit 1 controls the common breakTileDebris always-update gate.
        InitializeAnimation(assetRoot, position, interactionId,
            _underwater ? record.UnderwaterAnimation : record.Animation,
            record.Sound, flickers, playSound, alwaysUpdates: !underwater);
    }

    private protected override void OnNativeInitialization()
    {
        // breakTileDebris.@interac00 samples the live grass modifier at
        // state0, after allocation; only Ages selects underwater palette 6.
        if (!_underwater && InteractionId == Oracles.InteractionId.GrassDebris)
        {
            PaletteIndex = _grassModifier() & 3;
            SelectAnimation(_record.SeasonAnimations[PaletteIndex]);
        }
    }

    private static IReadOnlyDictionary<int, GrassDebrisDefinition>
        LoadDefinitions(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "effects/grass_debris.tsv",
            new GeneratedTableSchema(
                "grass debris",
                GeneratedTableKeySemantics.Unique,
                [
                    "interaction-id", "sprite", "tile-base", "palette",
                    "underwater-palette", "sound", "animation"
                ],
                ["interaction-id"],
                headerRequired: true));
        if (table.Rows.Count != 2)
        {
            throw new InvalidOperationException(
                "INTERAC_GRASSDEBRIS $00/$01 should have two rows, got " +
                $"{table.Rows.Count}.");
        }

        var definitions = new Dictionary<int, GrassDebrisDefinition>();
        foreach (GeneratedTableRow row in table.Rows)
        {
            int interactionId = row.HexByte(0);
            string sprite = row.RequiredString(1);
            int tileBase = row.UnsignedDecimal(2);
            int palette = row.UnsignedDecimal(3);
            int underwaterPalette = row.UnsignedDecimal(4);
            int sound = row.HexByte(5);
            if (interactionId is not (Oracles.InteractionId.GrassDebris or Oracles.InteractionId.RedGrassDebris) ||
                sprite != "spr_common_sprites" ||
                tileBase != 0x00 ||
                palette != 0 ||
                underwaterPalette != (interactionId == Oracles.InteractionId.GrassDebris &&
                    OracleAssetPack.GameFor(assetRoot) == OracleGame.Ages ? 6 : 0) ||
                sound != SoundId.SndCutGrass)
            {
                throw new InvalidOperationException(
                    $"Imported INTERAC_GRASSDEBRIS ${interactionId:x2} " +
                    "constants are invalid.");
            }

            Image source = OracleGraphicsCache.LoadImage(
                assetRoot + $"gfx/{sprite}.png");
            AnimationDefinition animationDefinition =
                OracleGraphicsCache.GetAnimationDefinition(
                    row.RequiredString(6));
            List<StationaryDebrisEffectFrameRecord> animation =
                BuildAnimation(animationDefinition, source, tileBase, palette);
            List<StationaryDebrisEffectFrameRecord> underwaterAnimation =
                BuildAnimation(
                    animationDefinition, source, tileBase, underwaterPalette);
            var seasonAnimations = new List<StationaryDebrisEffectFrameRecord>[4];
            seasonAnimations[0] = animation;
            for (int modifier = 1; modifier < 4; modifier++)
                seasonAnimations[modifier] = interactionId == Oracles.InteractionId.GrassDebris
                    ? BuildAnimation(animationDefinition,source,tileBase,modifier) : animation;

            bool validAnimation = animation.Count == 9 &&
                animation[^1].Duration == 0x7f &&
                (animation[^1].Parameter & 0x80) != 0;
            for (int frame = 0;
                 validAnimation && frame < animation.Count - 1;
                 frame++)
            {
                validAnimation = animation[frame].Duration == 4 &&
                    animation[frame].Parameter == 0;
            }
            if (!validAnimation)
            {
                throw new InvalidOperationException(
                    $"INTERAC_GRASSDEBRIS ${interactionId:x2} animation 0 " +
                    "is not its eight 4-update frames plus terminal sequence.");
            }

            definitions.Add(
                interactionId,
                new GrassDebrisDefinition(
                    interactionId, sound, animation, underwaterAnimation,seasonAnimations));
        }
        return definitions;
    }

    private static List<StationaryDebrisEffectFrameRecord> BuildAnimation(
        AnimationDefinition definition,
        Image source,
        int tileBase,
        int palette)
    {
        var animation = new List<StationaryDebrisEffectFrameRecord>();
        foreach (AnimationFrameDefinition frame in definition.Frames)
        {
            animation.Add(new StationaryDebrisEffectFrameRecord(
                OracleOamCompositor.BuildOamTexture(
                    source, frame.EncodedOam, tileBase, palette),
                frame.Duration,
                frame.Parameter));
        }
        return animation;
    }
}

internal sealed record GrassDebrisDefinition(
    int InteractionId,
    int Sound,
    List<StationaryDebrisEffectFrameRecord> Animation,
    List<StationaryDebrisEffectFrameRecord> UnderwaterAnimation,
    List<StationaryDebrisEffectFrameRecord>[] SeasonAnimations);
