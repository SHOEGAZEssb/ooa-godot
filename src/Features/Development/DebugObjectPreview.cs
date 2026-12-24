
namespace Oracles;

// presentation only: never allocate an actor or run its initialization/AI.
internal sealed partial class DebugObjectPreview(string assetRoot)
{
    private string AssetRoot => assetRoot;
    private readonly OracleGame _game = OracleAssetPack.GameFor(assetRoot);
    private ItemDropDatabase? _dropsSourceCache;
    private ItemDropDatabase _drops => _dropsSourceCache ??= new(AssetRoot);
    private readonly Dictionary<(bool Drop, int Id, int SubId), Texture2D?> _textures = new();

    internal Texture2D? GetTexture(DebugObjectEntry entry, bool isDrop)
    {
        var key = (isDrop, entry.Id, entry.SubId);
        if (_textures.TryGetValue(key, out Texture2D? texture))
            return texture;
        PreviewVisual? visual;
        if (isDrop)
        {
            ItemDropDatabaseVisualRecord drop = _drops.GetVisual(entry.SubId);
            visual = new(["spr_common_items"], [drop.Animation], drop.TileBase, drop.Palette);
        }
        else
            visual = EnemyVisual(entry.Id, entry.SubId);

        texture = visual is null ? null : BuildRepresentativeFrame(visual);
        if (texture is null && entry.Supported)
            throw new InvalidOperationException(
                $"Debug preview ${entry.Id:x2}:${entry.SubId:x2} has no visible imported sprite.");
        _textures.Add(key, texture);
        return texture;
    }

    private PreviewVisual? EnemyVisual(int id, int subId)
    {
        if (_game == OracleGame.Ages && AgesBossVisual(id, subId) is { } boss) return boss;
        var source = new RoomObjectRecord(0, 0, 0, RoomObjectKind.FixedEnemy,
            id, subId, 0, 1, 0, 0, 0, 0xff);
        if (id == EnemyId.Keese && KeeseDatabase.For(AssetRoot).TryGetDefinition(source,out var keese))
            return new([keese.SpriteName],[keese.IdleAnimation,keese.FlyAnimation],keese.TileBase,keese.Palette);
        if (EnemyDefinitionDatabase.For(AssetRoot).Definitions.TryGetValue(
            (id,id == EnemyId.PodobooTower ? 0 : subId),out var record))
        {
            return new(record.Sprites,record.Animations,record.TileBase,record.Palette,record.SourceGrayscaleInverted);
        }
        if (id is EnemyId.Crow or EnemyId.BlueCrow && CrowDatabase.For(AssetRoot).TryGet(id, subId, out var crow))
            return new([crow.SpriteName], [crow.PerchedRightAnimation], crow.TileBase, crow.Palette);
        if (id == EnemyId.Octorok && OctorokDatabase.For(AssetRoot).TryGetDefinition(source, out var octorok))
            return new([octorok.SpriteName], [octorok.DownAnimation], octorok.TileBase, octorok.Palette);
        if (id == EnemyId.Stalfos && StalfosDatabase.For(AssetRoot).TryGet(subId, out var stalfos))
            return new([stalfos.SpriteName], [stalfos.WalkAnimation], stalfos.TileBase, stalfos.Palette);
        return _game == OracleGame.Ages ? AgesEnemyVisual(source) : null;
    }

    private Texture2D? BuildRepresentativeFrame(PreviewVisual visual)
    {
        Image source = EnemyVisualSource.LoadComposite(visual.Sprites, AssetRoot);
        Texture2D? best = null;
        int bestArea = 0;
        // hidden/emerging enemies can start with empty OAM. Use the fullest
        // imported pose, retaining its cells, flips, palette and source polarity.
        foreach (string animation in visual.Animations)
        {
            foreach (AnimationFrameDefinition frame in
                OracleGraphicsCache.GetAnimationDefinition(animation).Frames)
            {
                (Texture2D texture, _) = visual.PaletteOverrides is null
                    ? OracleOamCompositor.BuildPositionedOamTexture(source, frame.EncodedOam,
                        visual.TileBase, visual.Palette, null, visual.Inverted)
                    : OracleOamCompositor.BuildPositionedOamTextureWithPaletteOverrides(source,
                        frame.EncodedOam, visual.TileBase, visual.Palette,
                        visual.PaletteOverrides, visual.Inverted);
                using Image pixels = texture.GetImage();
                Rect2I bounds = pixels.GetUsedRect();
                int area = bounds.Size.X * bounds.Size.Y;
                if (area <= bestArea) continue;
                best = texture;
                bestArea = area;
            }
        }
        return best;
    }

    private sealed record PreviewVisual(string[] Sprites, string[] Animations,
        int TileBase, int Palette, bool Inverted = true,
        IReadOnlyDictionary<int, Color[]>? PaletteOverrides = null);
}
