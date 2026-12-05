using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private readonly Dictionary<string, (FollowerArtwork Art, Texture2D[][] Poses)> _followerArt = [];

    internal void EnableFollowerArtwork(string key, FollowerArtwork artwork)
    {
        var images = artwork.Poses.Select(poses => poses.Select(pixels =>
        {
            using var image = Image.CreateFromData(FollowerArtwork.Size, FollowerArtwork.Size,
                false, Image.Format.Rgba8, pixels);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray()).ToArray();
        _followerArt.Add(key, (artwork, images));
        if (artwork.Cadence is { } cadence)
            _walk.EnableFollowerCadence(key, cadence);
    }

    internal void SeedFollowerFixture(string key, FollowerArtwork artwork)
    {
        EnableFollowerArtwork(key, artwork);
        _walk.SeedFollowerFixture(key);
    }

    private void DrawFollower(bool behindLink, Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.DisplayRoomFollower is not { } follower ||
            !_followerArt.TryGetValue(follower.ArtworkKey, out var sprites))
            return;

        int Pixel(ushort fixedPoint)
        {
            var value = fixedPoint >> 8;
            return !_walk.Room.Large && value >= 224 ? value - 256 : value;
        }

        var y = Pixel(follower.Position.Y);
        var drawsBehind = follower.Following ? follower.IsBehindLink(_walk.DisplayPosition)
            : y <= SmallRoomScroll.PixelPosition(_walk.DisplayPosition, _walk.Scrolling).Y;
        if (drawsBehind != behindLink)
            return;
        var facing = follower.PoseFacing;
        var pose = sprites.Poses[facing][sprites.Art.PoseAt(facing, follower.AnimationAge)];
        draw(pose, origin + new Vector2(Pixel(follower.Position.X), y + (follower.Elevation >> 8)) - pose.GetSize() / 2);
    }
}
