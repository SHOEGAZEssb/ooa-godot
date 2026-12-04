using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _shovelNorth = [];
    private Texture2D[] _shovelDirt = [];

    internal void EnableImportedShovel(ShovelRules rules, BreakableTiles tiles, ShovelArtwork? art)
    {
        _walk.EnableShovel(rules, tiles, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null);
        if (art is null)
            return;
        _shovelNorth = Enumerable.Range(0, ShovelArtwork.DigFrames)
            .Select(frame => Texture(art.DigNorth(frame), ShovelArtwork.Size)).ToArray();
        _shovelDirt = Enumerable.Range(0, ShovelArtwork.DirtFrames)
            .Select(frame => Texture(art.Dirt(frame), ShovelArtwork.Size)).ToArray();
    }

    internal void EquipFixtureShovel() => _walk.Inventory.Grant(InventoryItem.Shovel, 1);

    private Texture2D? ShovelPose()
        => _walk.Facing == 0 && _walk.ShovelFrame is { } pose && _shovelNorth.Length != 0 ? _shovelNorth[pose] : null;

    private void DrawShovelDirt(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.ShovelDirt is not { } puff || _shovelDirt.Length == 0)
            return;
        var art = _shovelDirt[puff.Frame];
        draw(art, origin + new Vector2(puff.X, puff.Y) - art.GetSize() / 2);
    }
}
