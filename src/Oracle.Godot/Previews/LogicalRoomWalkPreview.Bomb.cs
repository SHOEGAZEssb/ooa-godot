using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private OracleBombArtwork? _bombArtwork;
    private Texture2D[] _bombTextures = [];

    internal void EnableImportedBombs(OracleBombRules rules, BreakableTiles tiles, OracleBombArtwork? artwork)
    {
        _walk.EnableBombs(rules, tiles, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null);
        if (artwork is null)
            return;
        _bombArtwork = artwork;
        _bombTextures = Enumerable.Range(0, artwork.PoseCount)
            .Select(index => Texture(artwork.Frame(index), OracleBombArtwork.Size)).ToArray();
    }

    internal void EnableDungeonBreakEdges(DungeonBreakEdges rules) => _walk.EnableDungeonBreakEdges(rules);

    internal void EquipFixtureBombs()
    {
        _walk.Inventory.Grant(InventoryItem.Bomb, 1);
        _walk.SetBombStock(3);
    }

    private void DrawBomb(Vector2 origin, Action<Texture2D, Vector2> draw, bool held)
    {
        if (_walk.Scrolling is not null || _walk.Bomb is not { } bomb || _bombArtwork is not { } artwork || bomb.Held != held)
            return;
        var art = _bombTextures[artwork.FrameAt(bomb.Update)];
        var point = origin + new Vector2(bomb.Position.X >> 8, (bomb.Position.Y >> 8) + (bomb.Z >> 8));
        draw(art, point - art.GetSize() / 2);
    }
}
