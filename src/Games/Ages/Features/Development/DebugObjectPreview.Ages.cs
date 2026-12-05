namespace Oracles;

internal sealed partial class DebugObjectPreview
{
    private PreviewVisual? AgesBossVisual(int id, int subId)
    {
        if (id == 3 && subId == 0)
        {
            var actor = new TwinrovaDatabase(AssetRoot).Actor(id);
            return new(actor.Sprites, actor.Animations, actor.TileBase, actor.Palette, actor.SourceGrayscaleInverted);
        }
        if (id == 0x02 && subId == 0)
        {
            var veran=new VeranFinalDatabase(AssetRoot);var actor=veran.Actor(id);
            return new(actor.Sprites,actor.Animations,actor.TileBase,actor.Palette,
                actor.SourceGrayscaleInverted,veran.Palettes);
        }
        if (id == 0x7f && subId == 0)
        {
            var king = new KingMoblinDatabase(AssetRoot);
            var actor = king.Actor(id);
            return new(actor.Sprites, actor.Animations, actor.TileBase, actor.Palette,
                actor.SourceGrayscaleInverted, king.Palettes);
        }
        return null;
    }

    private PreviewVisual? AgesEnemyVisual(RoomObjectRecord source)
    {
        var enemies = EnemyDatabase.For(AssetRoot);
        if (enemies.TryGetImportedEnemyDefinition(source, out var common))
            return new(common.Sprites, common.Animations, common.TileBase, common.Palette,
                common.SourceGrayscaleInverted,
                source.Id == 0x47 ? enemies.ColorChangingGelPalettes : null);
        if (enemies.TryGetCrowDefinition(source, out var crow))
            return new([crow.SpriteName], [crow.PerchedRightAnimation], crow.TileBase, crow.Palette);
        return null;
    }
}
