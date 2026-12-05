using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D? _scenePushSprite;

    internal void EnablePushEpisode(RoomPushEpisode episode, IReadOnlyDictionary<ushort, NativeTextbox> lines, ActorMotion? actorMotion)
    {
        using var image = Image.CreateFromData(RoomPushEpisode.SpriteSize, RoomPushEpisode.SpriteSize,
            false, Image.Format.Rgba8, episode.Sprite);
        _scenePushSprite = ImageTexture.CreateFromImage(image);
        _walk.EnablePushEpisode(episode, lines, actorMotion);
    }

    private void DrawPushEpisodeProp(bool behindLink, Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.ScenePushBody is not { } body ||
            _scenePushSprite is not { } sprite)
            return;
        var y = body.Position.Y >> 8;
        if ((y <= (_walk.Position.Y >> 8)) == behindLink)
            draw(sprite, origin + new Vector2(body.Position.X >> 8, y) - sprite.GetSize() / 2);
    }
}
