using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private GrassCoverArtwork? _grassCover;
    private Texture2D[,]? _grassCoverFrames;

    internal void EnableGrassCover(GrassCoverArtwork artwork)
    {
        _grassCover = artwork;
        _grassCoverFrames = new Texture2D[4, 2];
        for (var season = 0; season < 4; season++)
        for (var phase = 0; phase < 2; phase++)
        {
            using var image = Image.CreateFromData(GrassCoverArtwork.Size, GrassCoverArtwork.Size, false,
                Image.Format.Rgba8, artwork.Pixels((Season)season, phase).ToArray());
            _grassCoverFrames[season, phase] = ImageTexture.CreateFromImage(image);
        }
    }

    private void DrawGrassCover(LogicalRoomVisual visual, Vector2 position, Vector2 origin,
        Action<Texture2D, Vector2> draw)
    {
        if (_grassCover is not { } cover || _grassCoverFrames is not { } frames ||
            _walk.InSideView || _walk.Scrolling is not null || _walk.GaleElevation is < 0 ||
            _walk.FeatherElevation < 0 || _walk.Pit?.ControlsLocked == true ||
            _walk.LavaPhase != LavaFallPhase.None || _walk.Swimming != FlipperStage.Dry)
            return;

        var x = (int)position.X;
        var y = (int)position.Y;
        var column = x >> 4;
        var row = (y + 5) >> 4;
        var layout = visual.Layout;
        if ((uint)column >= layout.Width || (uint)row >= layout.Height)
            return;

        var metatile = _walk.ChangedTiles.GetValueOrDefault(row * 16 + column, layout.TileAt(column, row));
        if (!cover.Contains(metatile))
            return;

        var texture = frames[(int)visual.OverworldSeason, GrassCoverArtwork.Phase(x, y)];
        draw(texture, origin + position - texture.GetSize() / 2);
    }
}
