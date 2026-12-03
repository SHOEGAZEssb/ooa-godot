using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Development viewport for a source-backed scripted chest.</summary>
public partial class ScriptedChestPreview : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left), ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private ScriptedChestAcquisition _chest = null!;
    private RoomTileState _tiles = null!;
    private RoomTerrain _terrain = null!;
    private GroundWalking _walking = null!;
    private NativeTextbox _box = null!;
    private RoomEntry _entry;
    private Game _game;
    private string _title = "";
    private WalkingPosition _position;
    private RoomCamera _camera;
    private Texture2D _background = null!, _open = null!, _treasure = null!;
    private Texture2D[,] _link = null!;
    private LinkWalkPose _pose = null!;
    private readonly Dictionary<int, Texture2D> _text = [];
    private ScriptedChestCapture? _capture;
    private bool _showcase;
    private bool _opened;
    private byte _tile;
    private int _frames;

    internal void Initialize(Game game, RoomEntry entry, GroundWalking walking, RoomCollision collision, RoomTerrain terrain, RoomLayout layout,
        ScriptedChestRecipe recipe, ScriptedChestCapture capture, NativeTextbox box, LinkWalkSprite link,
        Texture2D background, string title, bool check, bool showcase)
    {
        (_game, _entry, _walking, _terrain, _box, _background, _showcase, _tile) =
            (game, entry, walking, terrain, box, background, showcase, recipe.Tile);
        _title = title;
        _capture = check || showcase ? capture : null;
        _tiles = new RoomTileState(collision);
        _tiles.Replace(recipe.Tile, layout.TileAt(recipe.Tile & 15, recipe.Tile >> 4), collision.Tiles[recipe.Tile]);
        _chest = new ScriptedChestAcquisition(_tiles, recipe);
        _position = new WalkingPosition(0x7800, (ushort)(_capture is null ? 0x5800 : 0x3200));
        _camera = RoomCamera.CenterAt(_position, background.GetWidth(), background.GetHeight());
        _open = Texture(capture.OpenTile, 16, 16, Image.Format.Rgb8);
        _treasure = Texture(capture.Sprite, ScriptedChestCapture.SpriteSize, ScriptedChestCapture.SpriteSize, Image.Format.Rgba8);
        _pose = new LinkWalkPose(link, 0);
        _link = new Texture2D[4, link.FrameCount];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < link.FrameCount; frame++)
            _link[direction, frame] = Texture(link.RenderRgba(direction, frame), LinkWalkSprite.Size, LinkWalkSprite.Size, Image.Format.Rgba8);
        Bind("chest_confirm", Key.Z, JoyButton.A);
        Bind("chest_back", Key.X, JoyButton.B);
    }

    private static void Bind(StringName action, Key key, JoyButton button)
    {
        if (InputMap.HasAction(action))
            return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
    }

    public override void _PhysicsProcess(double delta)
    {
        try { Advance(); }
        catch (InvalidDataException error)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    private void Advance()
    {
        _frames++;
        var confirm = Input.IsActionJustPressed("chest_confirm");
        if (_box.IsOpen)
        {
            if (_showcase && _box.AwaitsInput)
            {
                GD.Print("NATIVE_SCRIPTED_CHEST_ON_SCREEN");
                SetPhysicsProcess(false);
            }
            else
            {
                _box.Tick(confirm || Input.IsActionJustPressed("chest_back") ||
                    (_capture is not null && _box.AwaitsInput), frameCounter: _frames);
                if (!_box.IsOpen)
                {
                    _chest.CloseText();
                    if (_capture is not null)
                    {
                        GD.Print($"NATIVE_SCRIPTED_CHEST_OK updates={ScriptedChestCapture.Frames}");
                        GetTree().Quit();
                    }
                }
            }
            QueueRedraw();
            return;
        }

        var walls = _walking.ScanWalls(_position, _tiles.Collisions);
        _chest.Tick(_position, (byte)_pose.Direction, walls, confirm || (_capture is not null && !_opened));
        if (!_opened && _chest.Open)
        {
            _opened = true;
            GD.Print($"SCRIPTED_CHEST_OPEN x={_position.X:x4} y={_position.Y:x4}");
        }
        if (_capture is { Complete: false } proof)
            proof.VerifyTick(_chest);
        if (_chest.Text is not null)
            _box.Open();
        if (!_chest.BlocksControl && _capture is null)
        {
            var buttons = DPad.None;
            foreach (var (action, mask) in Directions)
                if (Input.IsActionPressed(action))
                    buttons |= mask;
            var angle = _walking.AngleFor(buttons);
            if ((angle & 0x80) == 0)
                _position = _walking.MoveInRoom(_entry.Layout.Index, large: true, outdoors: false,
                    _tiles.Collisions, _position, angle, out walls, _terrain).Position;
            _pose.Tick(angle, false, buttons, walls);
        }
        _camera = _camera.Follow(_position, _background.GetWidth(), _background.GetHeight());
        QueueRedraw();
    }

    public override void _Draw()
    {
        var screen = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_camera.X, _camera.Y);
        DrawTextureRectRegion(_background, screen, new Rect2(camera, screen.Size));
        if (_chest.Open)
            Clip(_open, new Vector2((_tile & 15) * 16, _tile & 0xf0) - camera);
        if (_chest.Visible)
            Clip(_treasure, Pixel(_chest.TreasurePosition) + new Vector2(-12, 4));
        Clip(_link[_pose.Direction, _pose.Frame], Pixel(_position) - Vector2.One * (LinkWalkSprite.Size / 2));
        if (_box.ImageIndex is { } index)
        {
            if (!_text.TryGetValue(index, out var panel))
                _text[index] = panel = Texture(_box.RenderRgb(index), NativeTextbox.Width, NativeTextbox.Height, Image.Format.Rgb8);
            DrawTexture(panel, new Vector2(_box.Left, _box.Top));
        }
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} • {_title}", fontSize: 12);
        var label = _box.AwaitsInput ? "Z / X to continue" : _box.IsOpen ? " " : _chest.GrantedTreasure != 0
            ? "Treasure acquired • preview complete" : "Arrow keys / D-pad • Z to open the chest";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, screen.Size.Y + 15), label, fontSize: 10);
        Vector2 Pixel(WalkingPosition p) => new Vector2(p.X >> 8, p.Y >> 8) - camera;
        void Clip(Texture2D t, Vector2 at)
        {
            var rect = new Rect2(at, t.GetSize()).Intersection(screen);
            if (rect.HasArea())
                DrawTextureRectRegion(t, rect, new Rect2(rect.Position - at, rect.Size));
        }
    }

    private static Texture2D Texture(ReadOnlySpan<byte> pixels, int width, int height, Image.Format format)
    {
        using var image = Image.CreateFromData(width, height, false, format, pixels.ToArray());
        return ImageTexture.CreateFromImage(image);
    }
}
