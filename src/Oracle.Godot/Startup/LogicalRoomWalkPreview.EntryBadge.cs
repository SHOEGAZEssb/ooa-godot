using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private (RoomEntryBadge Badge, Texture2D Texture, int Phase)? _entryBadge;

    internal void UseStartupEntryBadge(Func<Stream?> open, byte tilesetFlags, Season season, bool resuming)
    {
        if (resuming && (_game == Game.Ages ? (tilesetFlags & 0x11) != 1 : _walk.Room.Address.Group != 0))
            return;
        using var source = open();
        if (source is null)
            return;
        var badge = RoomEntryBadge.Read(source, _game);
        var variant = _game == Game.Ages ? tilesetFlags >> 7 : (int)season;
        if ((resuming ? badge.ResumePhase : badge.OpeningPhase) is not { } phase)
            return;
        using var image = Image.CreateFromData(RoomEntryBadge.Width, RoomEntryBadge.Height, false,
            Image.Format.Rgba8, badge.Artwork(variant).ToArray());
        _entryBadge = (badge, ImageTexture.CreateFromImage(image), phase);
    }

    private void DrawEntryBadge(Action<Texture2D, Vector2> draw)
    {
        if (_entryBadge is not { } entry)
            return;
        if (entry.Badge.LeftAt(entry.Phase + Math.Max(0, _walk.Frame - 1)) is { } left)
            draw(entry.Texture, new(left, RoomEntryBadge.FieldTop));
        else
            _entryBadge = null;
    }
}
