
namespace Oracles;

/// <summary>
/// Imported graphics and animation records owned by globally dispatched
/// dungeon interactions rather than by the first dungeon that uses them.
/// </summary>
internal sealed class DungeonInteractionVisualDatabase
{
    public string AssetRoot { get; }

    private readonly Dictionary<string, DungeonInteractionVisual> _visuals =
        new(StringComparer.Ordinal);
    private readonly Dictionary<int, Color[]> _cubePalettes = new();

    internal DungeonInteractionVisualDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        LoadVisuals();
        LoadCubePalettes();
        ValidateContract();
    }

    internal DungeonInteractionVisual Visual(string key) =>
        _visuals.TryGetValue(key, out DungeonInteractionVisual record)
            ? record
            : throw new KeyNotFoundException(
                $"Dungeon interaction visual {key} was not imported.");

    internal IReadOnlyDictionary<int, Color[]> CubePalettes => _cubePalettes;

    private void LoadVisuals()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "objects/dungeon_interaction_visuals.tsv",
            new GeneratedTableSchema(
                "shared dungeon interaction visuals",
                GeneratedTableKeySemantics.Unique,
                [
                    "key", "sprites", "tile-base", "palette",
                    "source-grayscale-inverted", "animations-base64"
                ],
                ["key"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            DungeonInteractionVisual record = new(AssetRoot,
                row.RequiredString(0),
                row.SplitRequired(1, ','),
                row.UnsignedDecimal(2),
                row.UnsignedDecimal(3),
                row.Boolean01(4),
                row.EncodedAnimations(5));
            if (!_visuals.TryAdd(record.Key, record))
            {
                throw row.Invalid(
                    0,
                    "a unique shared dungeon interaction visual");
            }
        }
    }

    private void LoadCubePalettes()
    {
        Color[,] palettes = OracleGraphicsData.LoadPalette(
            AssetRoot + "objects/colored_cube_palettes.bin", 2, 6);
        for (int palette = 6; palette <= 7; palette++)
        {
            var colors = new Color[4];
            for (int shade = 0; shade < colors.Length; shade++)
                colors[shade] = palettes[palette, shade];
            _cubePalettes.Add(palette, colors);
        }
    }

    private void ValidateContract()
    {
        if (_visuals.Count != 43 ||
            Visual("enemy-attached-key") is not { TileBase: 0x0c, Palette: 5, Animations.Length: 1 } ||
            Visual("sarcophagus") is not { TileBase: 0x1c, Palette: 4, Animations.Length: 1 } ||
            Visual("falling-star") is not { TileBase: 18, Palette: 5, Animations.Length: 1 } ||
            Visual("rolling-sea") is not { TileBase: 14, Palette: 1, Animations.Length: 1 } ||
            Visual("sacred-soil") is not { TileBase: 10, Palette: 0, Animations.Length: 1 } ||
            Visual("burning-flame") is not { TileBase: 8, Palette: 2, Animations.Length: 1 } ||
            Visual("eyesoar-spawn") is not { TileBase: 8, Palette: 4, Animations.Length: 1 } ||
            Visual("colored-cube").Animations.Length != 30 ||
            Visual("eternal-spirit") is not
                { TileBase: 0, Palette: 1, Animations.Length: 1 } ||
            Visual("ancient-wood") is not
                { TileBase: 4, Palette: 0, Animations.Length: 1 } ||
            Visual("echoing-howl") is not
                { TileBase: 6, Palette: 3, Animations.Length: 1 } ||
            Visual("moving-side-platform").Animations.Length != 5 ||
            Visual("circular-side-platform").Animations.Length != 1 ||
            Visual("minecart").Animations.Length != 4 ||
            Visual("grotto-crystal") is not
                { TileBase: 0x12, Palette: 1, Animations.Length: 2 } ||
            Visual("grotto-crystal-break") is not
                { TileBase: 0x40, Palette: 4, Animations.Length: 1 } ||
            Visual("grotto-orb") is not
                { TileBase: 0x1e, Palette: 0, Animations.Length: 2 } ||
            Visual("subterror-dirt") is not
                { TileBase: 0, Palette: 6, Animations.Length: 1 } ||
            Visual("shadow-hag-shadow") is not
                { TileBase: 0, Palette: 0, Animations.Length: 5 } ||
            Visual("rotatable-seed-thing") is not
                { TileBase: 0x1a, Palette: 2, Animations.Length: 4 } ||
            Visual("minecart-gate") is not
                { TileBase: 0x10, Palette: 0, Animations.Length: 4 } ||
            Visual("head-thwomp-fireball") is not
                { TileBase: 0, Palette: 2, Animations.Length: 1 } ||
            Visual("head-thwomp-fireball-impact") is not
                { TileBase: 0x26, Palette: 3, Animations.Length: 1 } ||
            Visual("head-thwomp-circular-projectile") is not
                { TileBase: 0x14, Palette: 2, Animations.Length: 1 } ||
            Visual("head-thwomp-boulder") is not
                { TileBase: 0, Palette: 5, Animations.Length: 1 } ||
            Visual("head-thwomp-boulder-impact") is not
                { TileBase: 2, Palette: 3, Animations.Length: 1 } ||
            Visual("essence-pedestal") is not
                { TileBase: 0, Palette: 4, Animations.Length: 1 } ||
            Visual("essence-glow") is not
                { TileBase: 6, Palette: 4, Animations.Length: 1 } ||
            Visual("energy-bead").Animations.Length != 16 ||
            Visual("pumpkin-projectile").Animations.Length != 1 ||
            _cubePalettes.Count != 2)
        {
            throw new InvalidOperationException(
                "Imported shared dungeon interaction visuals are incomplete.");
        }
    }

}

internal readonly record struct DungeonInteractionVisual(
    string AssetRoot,
    string Key,
    string[] Sprites,
    int TileBase,
    int Palette,
    bool SourceGrayscaleInverted,
    string[] Animations)
{
    internal EnemyAnimationPlayer CreateAnimationPlayer(Node2D owner, int? initialAnimation = null,
        IReadOnlyList<int>? paletteVariants = null)
    {
        var player = new EnemyAnimationPlayer(owner, Animations.Length);
        player.Load(EnemyVisualSource.LoadComposite(Sprites, AssetRoot), Animations, TileBase, Palette,
            sourceGrayscaleInverted: SourceGrayscaleInverted, paletteVariants: paletteVariants);
        if (initialAnimation is int animation) player.SetAnimation(animation);
        return player;
    }

    internal static DungeonInteractionVisual LoadStandalone(string root, string key)
    {
        var table = GeneratedTable.Load(root + $"objects/dungeon_{key}_visual.tsv",
            new($"native {key} graphics", GeneratedTableKeySemantics.Unique,
                ["sprite", "tile-base", "palette", "source-grayscale-inverted", "animations-base64", "source"],
                ["sprite"], headerRequired: true));
        var row = table.SingleRow();
        _ = row.RequiredString(5);
        return new(root, key, [row.RequiredString(0)], row.UnsignedDecimal(1),
            row.UnsignedDecimal(2), row.Boolean01(3), row.EncodedAnimations(4));
    }
}
