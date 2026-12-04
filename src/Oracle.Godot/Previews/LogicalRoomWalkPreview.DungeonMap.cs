using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private static readonly StringName MapAction = "logical_dungeon_map";
    private Func<byte, Stream?>? _readMapArtwork;
    private readonly Dictionary<byte, MapArtwork> _mapArtwork = [];
    private DungeonMapView? _map;
    private byte[] _mapGlyphs = [];

    private sealed record MapArtwork(Texture2D Shell, Dictionary<byte, Texture2D> Glyphs,
        byte FloorBase, byte BossFloor, Texture2D[] Icons);

    internal void EnableDungeonMap(DungeonLayoutCatalog floors, DungeonMapRules rules, Func<byte, Stream?> artwork)
    {
        _walk.EnableDungeonMap(floors, rules);
        _readMapArtwork = artwork;
        Bind(MapAction, Key.M, JoyButton.Back);
    }

    internal void SeedDungeonMapFixture()
    {
        if (_walk.OpenDungeonMap() is not { } view || !LoadMapArtwork(view.Dungeon))
            throw new InvalidDataException("This dungeon map fixture needs native floor data and menu artwork.");
        _walk.DungeonItems.GrantMap(view.Dungeon);
        _walk.DungeonItems.GrantCompass(view.Dungeon);
    }

    private bool TickDungeonMap()
    {
        if (KeepGaleDepartureMap())
            return false;
        if (TickGaleMap())
            return true;
        if (_readMapArtwork is null && _worldMapArt is null)
            return false;
        if (Input.IsActionJustPressed(MapAction))
        {
            if (!OpeningMenusAvailable)
            {
                GD.Print($"ORACLE_PLAY_MENU_LOCKED {_game} {_walk.Room.Address} DungeonMap");
                return false;
            }
            if (_map is not null)
            {
                _map = null;
                GD.Print($"LOGICAL_ROOM_DUNGEON_MAP_CLOSED {_game} {_walk.Room.Address}");
            }
            else if (_overworldMap is not null)
            {
                _overworldMap = null;
                GD.Print($"LOGICAL_ROOM_OVERWORLD_MAP_CLOSED {_game} {_walk.Room.Address}");
            }
            else if (!_walk.ControlsLocked && _walk.Scrolling is null && _walk.ActiveMinecart is null &&
                _activeItemText is null && _equipmentMenu?.IsOpen != true &&
                _walk.OpenDungeonMap() is { } view && LoadMapArtwork(view.Dungeon))
            {
                _map = view;
                ObserveMap("OPEN");
            }
            else if (!_walk.ControlsLocked && _walk.Scrolling is null && _activeItemText is null &&
                _equipmentMenu?.IsOpen != true && _worldMapArt is not null && _walk.OpenOverworldMap() is { } world)
            {
                _overworldMap = world;
                GD.Print($"LOGICAL_ROOM_OVERWORLD_MAP_OPEN {_game} {_walk.Room.Address} cursor={world.Cursor:x2}");
            }
            else
                return false; // another modal screen can handle Select
            QueueRedraw();
            return true;
        }

        if (_map is not { } map)
            return TickOverworldMapCursor();
        var direction = Input.IsActionJustPressed("ui_up") ? 1 : Input.IsActionJustPressed("ui_down") ? -1 : 0;
        if (map.MoveFloor(direction))
            ObserveMap("FLOOR");
        QueueRedraw();
        return true;
    }

    private void ObserveMap(string action)
    {
        if (_map is not { } map)
            return;
        _mapGlyphs = map.Glyphs();
        GD.Print($"LOGICAL_ROOM_DUNGEON_MAP_{action} {_game} {_walk.Room.Address} " +
            $"dungeon={map.Dungeon} floor={map.Floor} cell={map.CurrentCell} map={map.HasMap} compass={map.HasCompass}");
    }

    private bool LoadMapArtwork(byte dungeon)
    {
        if (_mapArtwork.ContainsKey(dungeon))
            return true;
        using var pack = _readMapArtwork?.Invoke(dungeon);
        if (pack is null)
            return false;
        using var reader = new BinaryReader(pack, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORDV\x02"u8) || reader.ReadByte() != (byte)_game || reader.ReadByte() != dungeon)
            throw new InvalidDataException("Invalid dungeon map artwork header.");
        var count = reader.ReadByte();
        var shell = ReadRgbTexture(reader, 160, 144);
        var glyphs = new Dictionary<byte, Texture2D>();
        for (var index = 0; index < count; index++)
            glyphs.Add(reader.ReadByte(), ReadRgbTexture(reader, 8, 8));
        var floorBase = reader.ReadByte();
        var bossFloor = reader.ReadByte();
        var widths = new[] { 8, 8, 8, 16, 16, 16, 8 };
        var icons = new Texture2D[widths.Length];
        for (var index = 0; index < widths.Length; index++)
        {
            var width = widths[index];
            var pixels = reader.ReadBytes(width * 16 * 4);
            if (pixels.Length != width * 16 * 4)
                throw new InvalidDataException("Truncated dungeon map icon.");
            using var image = Image.CreateFromData(width, 16, false, Image.Format.Rgba8, pixels);
            icons[index] = ImageTexture.CreateFromImage(image);
        }
        if (count != 21 || pack.ReadByte() != -1)
            throw new InvalidDataException("Unexpected dungeon map artwork length.");
        _mapArtwork.Add(dungeon, new(shell, glyphs, floorBase, bossFloor, icons));
        return true;
    }

    private bool DrawDungeonMap()
    {
        if (_map is not { } map)
            return DrawOverworldMap();
        var art = _mapArtwork[map.Dungeon];
        DrawTexture(art.Shell, Vector2.Zero);
        for (var cell = 0; cell < _mapGlyphs.Length; cell++)
        {
            var position = new Vector2(80 + (cell % 8) * 8, 40 + (cell / 8) * 8);
            DrawTexture(art.Glyphs[_mapGlyphs[cell]], position);
        }
        if (map.CurrentCell is >= 0 and < DungeonFloor.CellCount)
            DrawTexture(art.Icons[0], new Vector2(80 + map.CurrentCell % 8 * 8, 32 + map.CurrentCell / 8 * 8));
        DrawTexture(art.Icons[0], new Vector2(36, FloorY(map.CurrentFloor)));
        DrawTexture(art.Icons[1], new Vector2(22, FloorY(map.Floor)));
        if (map.HasCompass && art.BossFloor > 0)
            DrawTexture(art.Icons[2], new Vector2(48, art.BossFloor - 16));
        if (map.HasMap)
            DrawTexture(art.Icons[3], new Vector2(8, 110));
        if (map.HasCompass)
            DrawTexture(art.Icons[4], new Vector2(32, 110));
        if (map.HasBossKey)
            DrawTexture(art.Icons[5], new Vector2(8, 128));
        if (map.KeyCount > 0)
            DrawTexture(art.Icons[6], new Vector2(32, 128));
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} • dungeon map", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 157),
            $"Floor {map.Floor + 1}/{map.FloorCount} · Keys {map.KeyCount} · Map {(map.HasMap ? "yes" : "no")} · Compass {(map.HasCompass ? "yes" : "no")}",
            fontSize: 10);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 170), "Up / Down: floor · M: return", fontSize: 10);
        return true;

        int FloorY(int floor) => art.FloorBase + (map.FloorCount - 1 - floor) * 8 - 16;
    }
}
