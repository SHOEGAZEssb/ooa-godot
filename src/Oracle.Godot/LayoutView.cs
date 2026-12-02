using Godot;
using Oracle.Core;
using System.Globalization;

namespace Oracle.Desktop;

/// <summary>Development-only view of one generated layout, not a game renderer.</summary>
public partial class LayoutView : Node2D
{
    private RoomLayout? _layout;
    private LayoutAddress _address;
    private Game _game;

    public override void _Ready()
    {
        try
        {
            var args = OS.GetCmdlineUserArgs();
            _game = ParseGame(Option(args, "--game=") ?? "ages");
            var room = Option(args, "--room=") ?? "0000";
            if (room.Length != 4 || !ushort.TryParse(room, NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out var id))
                throw new ArgumentException("Expected --room=GGII in four hexadecimal digits.");
            _address = new LayoutAddress((byte)(id >> 8), (byte)id);

            var path = $"res://assets/oracle/{_game.ToString().ToLowerInvariant()}.orly";
            using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (file is null)
                throw new IOException($"Could not open {path}. Run the source importer first.");
            using var bytes = new MemoryStream(file.GetBuffer((long)file.GetLength()), writable: false);
            var pack = LayoutPack.Read(bytes, _game);
            _layout = pack.Get(_address);

            if (args.Contains("--check"))
            {
                GD.Print($"LAYOUT_OK {_game} {_address} {_layout.Width}x{_layout.Height} stride={_layout.Stride} count={pack.Count}");
                GetTree().Quit();
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    public override void _Draw()
    {
        if (_layout is not { } layout)
            return;

        DrawString(ThemeDB.FallbackFont, new Vector2(8, 16), $"{_game} {_address} • metatile IDs", fontSize: 12);
        for (var y = 0; y < layout.Height; y++)
        for (var x = 0; x < layout.Width; x++)
        {
            var value = layout.TileAt(x, y);
            var shade = 0.2f + ((value & 31) / 31f * 0.4f);
            var origin = new Vector2(8 + x * 16, 24 + y * 16);
            DrawRect(new Rect2(origin, new Vector2(15, 15)), new Color(shade, shade, shade));
            DrawString(ThemeDB.FallbackFont, origin + new Vector2(1, 11), value.ToString("X2"), fontSize: 8);
        }
    }

    private static string? Option(string[] args, string key) =>
        args.SingleOrDefault(arg => arg.StartsWith(key, StringComparison.Ordinal))?[key.Length..];

    private static Game ParseGame(string name) => name switch
    {
        "ages" => Game.Ages,
        "seasons" => Game.Seasons,
        _ => throw new ArgumentException($"Unsupported game: {name}."),
    };
}
