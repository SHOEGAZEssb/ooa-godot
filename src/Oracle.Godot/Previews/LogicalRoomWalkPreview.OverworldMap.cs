using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private sealed record WorldMapArt(Texture2D Unknown, Texture2D Known, Texture2D CursorLeft,
        Texture2D CursorRight, Texture2D Arrow, Vector2 Origin, int Width);
    private WorldMapArt? _worldMapArt;
    private OverworldMapView? _overworldMap;

    internal void EnableOverworldMap(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("OROV\x01"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid ordinary overworld map artwork.");
        var width = reader.ReadByte();
        var left = reader.ReadByte();
        var top = reader.ReadByte();
        if (width != (_game == Game.Ages ? 14 : 16) || left + width > 20 || top + width > 18)
            throw new InvalidDataException("Invalid overworld grid bounds.");
        var unknown = ReadRgbTexture(reader, 160, 144);
        var known = ReadRgbTexture(reader, 160, 144);
        var cursor = ReadIcon(reader);
        var arrow = ReadIcon(reader);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the overworld map.");
        cursor.FlipX();
        arrow.FlipY();
        using (cursor)
        using (arrow)
        {
            var cursorRight = ImageTexture.CreateFromImage(cursor);
            cursor.FlipX();
            _worldMapArt = new(unknown, known, ImageTexture.CreateFromImage(cursor), cursorRight,
                ImageTexture.CreateFromImage(arrow), new(left * 8, top * 8), width);
        }
        _walk.EnableOverworldMap();
        Bind(MapAction, Key.M, JoyButton.Back);

        static Image ReadIcon(BinaryReader reader)
        {
            var bytes = reader.ReadBytes(8 * 16 * 4);
            if (bytes.Length != 8 * 16 * 4)
                throw new InvalidDataException("Truncated overworld map icon.");
            return Image.CreateFromData(8, 16, false, Image.Format.Rgba8, bytes);
        }
    }

    internal void SeedOverworldMapFixture()
    {
        if (_worldMapArt is null || _walk.OpenOverworldMap() is not { } view)
            throw new InvalidDataException("This fixture needs the ordinary overworld map.");
        // Seed prior visits only; the player's position and subsequent visits are unchanged.
        var left = Math.Clamp((view.Current & 15) - 3, 0, view.Width - 6);
        var top = Math.Clamp((view.Current >> 4) - 2, 0, view.Width - 5);
        for (var y = top; y < top + 5; y++)
        for (var x = left; x < left + 6; x++)
            _walk.SeedRoomFlags(new(0, (byte)(y * 16 + x)), DungeonMapRules.VisitedFlag);
    }

    private bool TickOverworldMapCursor()
    {
        if (_overworldMap is not { } map)
            return false;
        foreach (var (action, mask) in Directions)
            if (Input.IsActionJustPressed(action) && map.Move(mask))
            {
                GD.Print($"LOGICAL_ROOM_OVERWORLD_MAP_CURSOR {_game} cursor={map.Cursor:x2}");
                break;
            }
        QueueRedraw();
        return true;
    }

    private bool DrawOverworldMap()
    {
        if (_overworldMap is not { } map || _worldMapArt is not { } art)
            return false;
        DrawTexture(art.Unknown, Vector2.Zero);
        for (var y = 0; y < art.Width; y++)
        for (var x = 0; x < art.Width; x++)
            if (map.IsVisible((byte)(y * 16 + x)))
            {
                var cell = new Rect2(art.Origin + new Vector2(x * 8, y * 8), new(8, 8));
                DrawTextureRectRegion(art.Known, cell, cell);
            }
        var gale = _walk.GaleMenu ?? _galeDepartureMap;
        if (gale is not null && _galeMarkers.Length != 0)
            foreach (var destination in gale.Destinations)
                DrawTexture(_galeMarkers[Engine.GetPhysicsFrames() >> 3 & 3],
                    art.Origin + Point(destination.Room.Index) + new Vector2(0, -4));
        var cursor = art.Origin + Point(gale?.Selected.Room.Index ?? map.Cursor);
        if ((Engine.GetPhysicsFrames() & 32) == 0)
            DrawTexture(art.Arrow, art.Origin + Point(map.Current) + new Vector2(0, -10));
        DrawTexture(art.CursorLeft, cursor + new Vector2(-4, -4));
        DrawTexture(art.CursorRight, cursor + new Vector2(4, -4));
        if (gale is not null && _galePrompt != GalePrompt.None &&
            (_galePrompt == GalePrompt.GoBack ? _galeExit : _galeChoices.GetValueOrDefault(gale.Selected.Room.Index)) is { } choices)
            DrawTexture(choices[_galeChoice], new Vector2(8, 96));
        if (_galeDepartureMap is not null)
            DrawRect(new Rect2(0, 0, 160, 144), new Color(1, 1, 1, Math.Min(_walk.GaleFade, 31) / 31f));
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), gale is null ? $"{_game} • overworld map" : $"{_game} • Gale Seed travel", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 158), gale is null ? "Arrows: browse · M: return" : "Arrows: select · Z: choose · X: go back", fontSize: 10);
        return true;

        static Vector2 Point(byte room) => new((room & 15) * 8, (room >> 4) * 8);
    }
}
