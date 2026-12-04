using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private readonly Dictionary<(TilesetAtlas Atlas, byte Open, byte Closed, ScreenEdge Side), Texture2D> _railDoorArt = [];

    internal void EnableImportedRailDoors(RailDoorRules rules)
        => _walk.EnableRailDoors(rules, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null);

    private void DrawRailDoor(LogicalRoomVisual room, Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.RailDoorVisual is not { } frame)
            return;
        var key = (room.Atlas, frame.Open, frame.Closed, frame.Side);
        if (!_railDoorArt.TryGetValue(key, out var texture))
        {
            var open = room.Atlas.RenderMetatileRgb(frame.Open);
            var closed = room.Atlas.RenderMetatileRgb(frame.Closed);
            for (var y = 0; y < 16; y++)
            for (var x = 0; x < 16; x++)
            {
                var openHalf = frame.Side switch
                {
                    ScreenEdge.Up => y >= 8,
                    ScreenEdge.Right => x < 8,
                    ScreenEdge.Down => y < 8,
                    _ => x >= 8,
                };
                if (openHalf)
                    continue;
                var source = frame.Side is ScreenEdge.Up or ScreenEdge.Down
                    ? (((y + 8) & 15) * 16 + x) * 3
                    : (y * 16 + ((x + 8) & 15)) * 3;
                closed.AsSpan(source, 3).CopyTo(open.AsSpan((y * 16 + x) * 3, 3));
            }
            using var image = Image.CreateFromData(16, 16, false, Image.Format.Rgb8, open);
            _railDoorArt.Add(key, texture = ImageTexture.CreateFromImage(image));
        }
        draw(texture, origin + new Vector2((frame.Cell & 15) * 16, (frame.Cell >> 4) * 16));
    }
}
