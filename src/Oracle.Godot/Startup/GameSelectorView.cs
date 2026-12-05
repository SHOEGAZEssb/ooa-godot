using System.IO.Compression;
using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>The stacked two-game launcher, shown before selecting a game-specific startup.</summary>
internal sealed partial class GameSelectorView : Control
{
    private static readonly Color AgesAccent = new("#78cfff");
    private static readonly Color SeasonsAccent = new("#ffb86b");
    private static readonly Vector2I LauncherScale = new(480, 270);
    private static readonly Rect2 LogoBox = new(16, 16, 144, 90);
    private readonly GameSelector _state = new();
    private PanelArtwork _ages = null!, _seasons = null!;
    private Window? _window;
    private Vector2I _previousScale;
    private Window.ContentScaleAspectEnum _previousAspect;
    private GradientTexture2D? _shade;
    private double _updates;
    private bool _acceptInput;
    private bool _leaving;
    private FrontendInput _previousOptions;
    private int _optionRow;
    private int _slot;
    private Func<Game, StartupSaveDirectory> _files = null!;
    private FileDialog _dialog = null!;
    private AudioStreamPlayer _tone = null!;
    private bool _exporting;
    private bool _pickingFile;
    private bool _replaceYes;
    private IPendingSlotWrite? _pending;
    private string? _transferNotice;
    private string _slotName = "EMPTY";
    private bool _canExport;
    internal event Action<Game>? GameSelected;

    private sealed record TexturePair(Texture2D Normal, Texture2D Dimmed)
    {
        internal Texture2D At(bool selected) => selected ? Normal : Dimmed;
    }

    private sealed record PanelArtwork(TexturePair Panorama, TexturePair Logo,
        TexturePair Wood, Texture2D Transfer, TexturePair Cursor, Texture2D Font, AudioStreamWav Move, AudioStreamWav Confirm);

    internal void Initialize(Func<string, string, Stream> open, Func<Game, StartupSaveDirectory> files)
    {
        _files = files;
        _ages = Load("ages", "singing");
        _seasons = Load("seasons", "dance");
        _shade = new GradientTexture2D
        {
            Gradient = new Gradient { Colors = [Colors.Transparent, new Color(0, 0, 0, .85f)] },
            Width = 1,
            Height = 128,
            FillFrom = Vector2.Zero,
            FillTo = new(0, 1),
        };
        TextureFilter = TextureFilterEnum.Nearest;

        PanelArtwork Load(string game, string illustration)
        {
            using var panorama = open($"{game}-opening-{illustration}", "orpn");
            return new(ReadTexture(panorama, "ORPN\x01"u8, 200, 144, rgba: false),
                ReadCutout("logo", 144, 90), ReadCutout("wood", 96, 16),
                ReadCutout("transfer", 160, 144).Normal, ReadCutout("cursor", 8, 16), ReadCutout("font", 128, 128).Normal,
                NativePcmOutput.ReadWave(open($"{game}-selector-move", "wav"), oneShot: true),
                NativePcmOutput.ReadWave(open($"{game}-selector-confirm", "wav"), oneShot: true));

            TexturePair ReadCutout(string name, int width, int height)
            {
                using var source = open($"{game}-selector-{name}", "orsl");
                return ReadTexture(source, "ORSL\x01"u8, width, height, rgba: true);
            }
        }
    }

    public override void _Ready()
    {
        _tone = new AudioStreamPlayer();
        AddChild(_tone);
        _dialog = new FileDialog
        {
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = [$"*{StartupSaveDirectory.TransferExtension} ; Oracle rewrite saves"],
            UseNativeDialog = true,
            Unresizable = false,
        };
        _dialog.FileSelected += TransferSelected;
        _dialog.Canceled += () =>
        {
            _pickingFile = false;
            _previousOptions = SampleButtons();
        };
        AddChild(_dialog);
        _window = GetWindow();
        (_previousScale, _previousAspect) = (_window.ContentScaleSize, _window.ContentScaleAspect);
        _window.ContentScaleSize = LauncherScale;
        _window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        GetViewport().SizeChanged += Resize;
        Resize();
        GD.Print("ORACLE_GAME_SELECTOR_READY");
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Resize;
        RestoreWindow();
    }

    private void Resize()
    {
        Size = GetViewportRect().Size;
        QueueRedraw();
    }

    private void RestoreWindow()
    {
        if (_window is null)
            return;
        (_window.ContentScaleSize, _window.ContentScaleAspect) = (_previousScale, _previousAspect);
        _window = null;
    }

    public override void _Process(double delta)
    {
        if (_leaving)
            return;
        var buttons = SampleButtons();
        if (!_acceptInput)
        {
            _acceptInput = buttons == FrontendInput.None;
            buttons = FrontendInput.None;
        }
        _updates += Math.Min(delta, 0.1) * StartupAttract.UpdatesPerSecond;
        while (_updates >= 1)
        {
            _updates--;
            if (_state.OptionsOpened)
                TickOptions(buttons);
            else
            {
                var previous = (_state.Selected, _state.OptionsSelected);
                _state.Tick(buttons);
                if (_state.OptionsOpened)
                {
                    PlaySound(confirm: true);
                    BeginOptions(buttons);
                }
                else if (previous != (_state.Selected, _state.OptionsSelected))
                    PlaySound(confirm: false);
            }
        }
        if (_state.PlayRequested is { } selected)
        {
            _leaving = true;
            PlaySound(confirm: true);
            var tone = _tone;
            tone.Reparent(GetTree().Root);
            tone.Finished += tone.QueueFree;
            Hide();
            RestoreWindow();
            GD.Print($"ORACLE_GAME_SELECTED {selected}");
            GameSelected?.Invoke(selected);
            return;
        }
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_leaving)
            return;
        switch (@event)
        {
            case InputEventMouseMotion motion:
                Point(motion.Position, confirm: false);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                Point(click.Position, confirm: true);
                break;
            case InputEventScreenTouch { Pressed: true } touch:
                Point(touch.Position, confirm: true);
                break;
        }
    }

    private PanelArtwork SelectedArt => _state.Selected == Game.Ages ? _ages : _seasons;

    private void PlaySound(bool confirm)
    {
        _tone.Stream = confirm ? SelectedArt.Confirm : SelectedArt.Move;
        _tone.Play();
    }

    private void Point(Vector2 point, bool confirm)
    {
        if (_state.OptionsOpened)
        {
            if (_pickingFile)
                return;
            if (_pending is not null)
            {
                var rect = OptionsBoard();
                var pixel = (point - rect.Position) / rect.Size * new Vector2(160, 144);
                if (pixel.Y is >= 100 and < 124 && pixel.X is >= 32 and < 144)
                {
                    var yes = pixel.X < 88;
                    if (yes != _replaceYes)
                        PlaySound(confirm: false);
                    _replaceYes = yes;
                    if (confirm)
                        FinishImport(_replaceYes);
                }
                AcceptEvent();
                return;
            }
            if (_transferNotice is not null)
            {
                if (confirm)
                {
                    PlaySound(confirm: true);
                    _transferNotice = null;
                }
                AcceptEvent();
                return;
            }
            if (OptionsBoard().HasPoint(point))
            {
                var rect = OptionsBoard();
                var boardPoint = (point - rect.Position) / rect.Size * new Vector2(160, 144);
                var rowY = boardPoint.Y - 48;
                var row = (int)(rowY / 24);
                if (rowY >= 0 && (uint)row < 4 && rowY % 24 < 16 && boardPoint.X is >= 12 and < 148)
                {
                    if (row != _optionRow)
                        PlaySound(confirm: false);
                    _optionRow = row;
                    if (confirm)
                    {
                        if (row == 0 && boardPoint.X < 28)
                            ChangeSlot(-1);
                        else
                            ActivateOption(FrontendInput.None);
                    }
                }
            }
            AcceptEvent();
            return;
        }
        var half = Size.Y * .5f;
        var game = point.Y < half ? Game.Ages : Game.Seasons;
        var rowStart = game == Game.Ages ? 0f : half;
        var options = new Rect2(Size.X - 112, rowStart + half - 32, 96, 16);
        var previous = (_state.Selected, _state.OptionsSelected);
        _state.Point(game, options.HasPoint(point), confirm);
        if (_state.OptionsOpened)
        {
            PlaySound(confirm: true);
            BeginOptions(FrontendInput.None);
        }
        else if (previous != (_state.Selected, _state.OptionsSelected))
            PlaySound(confirm: false);
        AcceptEvent();
    }

    private static FrontendInput SampleButtons()
    {
        var buttons = FrontendInput.None;
        if (KeyDown(Key.Up, Key.W)) buttons |= FrontendInput.Up;
        if (KeyDown(Key.Down, Key.S)) buttons |= FrontendInput.Down;
        if (KeyDown(Key.Left, Key.A)) buttons |= FrontendInput.Left;
        if (KeyDown(Key.Right, Key.D)) buttons |= FrontendInput.Right;
        if (KeyDown(Key.Enter, Key.KpEnter) || Input.IsPhysicalKeyPressed(Key.I)) buttons |= FrontendInput.Start;
        if (KeyDown(Key.Z, Key.K)) buttons |= FrontendInput.A;
        if (KeyDown(Key.X, Key.Escape) || Input.IsPhysicalKeyPressed(Key.L)) buttons |= FrontendInput.B;
        foreach (var pad in Input.GetConnectedJoypads())
        {
            var x = Input.GetJoyAxis(pad, JoyAxis.LeftX);
            var y = Input.GetJoyAxis(pad, JoyAxis.LeftY);
            if (Input.IsJoyButtonPressed(pad, JoyButton.DpadUp) || y < -.5f) buttons |= FrontendInput.Up;
            if (Input.IsJoyButtonPressed(pad, JoyButton.DpadDown) || y > .5f) buttons |= FrontendInput.Down;
            if (Input.IsJoyButtonPressed(pad, JoyButton.DpadLeft) || x < -.5f) buttons |= FrontendInput.Left;
            if (Input.IsJoyButtonPressed(pad, JoyButton.DpadRight) || x > .5f) buttons |= FrontendInput.Right;
            if (Input.IsJoyButtonPressed(pad, JoyButton.A)) buttons |= FrontendInput.A;
            if (Input.IsJoyButtonPressed(pad, JoyButton.B)) buttons |= FrontendInput.B;
            if (Input.IsJoyButtonPressed(pad, JoyButton.Start)) buttons |= FrontendInput.Start;
        }
        return buttons;

        static bool KeyDown(Key a, Key b) => Input.IsPhysicalKeyPressed(a) || Input.IsPhysicalKeyPressed(b);
    }

    public override void _Draw()
    {
        if (_shade is null || Size.X <= 0 || Size.Y <= 0)
            return;
        var half = Size.Y * .5f;
        DrawPanel(Game.Ages, _ages, new Rect2(0, 0, Size.X, half), AgesAccent, "UP / DOWN TO SELECT     A / ENTER TO PLAY");
        DrawPanel(Game.Seasons, _seasons, new Rect2(0, half, Size.X, half), SeasonsAccent, "NEW GAME · OPENING");

        if (_state.OptionsOpened)
            DrawOptions();
    }

    private void DrawPanel(Game game, PanelArtwork art, Rect2 panel, Color accent, string hint)
    {
        var selected = _state.Selected == game;
        var texture = art.Panorama.At(selected);
        var scale = Math.Max(panel.Size.X / 180, panel.Size.Y / 144);
        var origin = panel.Position + new Vector2(-_state.Scroll(game) * .5f * scale, (panel.Size.Y - 144 * scale) * .12f);
        DrawRect(panel, Colors.Black);
        var picture = new Rect2(origin, texture.GetSize() * scale).Intersection(panel);
        if (picture.HasArea())
            DrawTextureRectRegion(texture, picture, new((picture.Position - origin) / scale, picture.Size / scale));
        if (selected)
            DrawRect(new Rect2(panel.Position, new Vector2(3, panel.Size.Y)), accent);

        var shadeHeight = Math.Min(120, panel.Size.Y);
        DrawTextureRect(_shade!, new Rect2(panel.Position + new Vector2(0, panel.Size.Y - shadeHeight),
            new Vector2(panel.Size.X, shadeHeight)), false);
        var logo = art.Logo.At(selected);
        var title = new Rect2(panel.Position + LogoBox.Position, LogoBox.Size).Intersection(panel);
        if (title.HasArea())
            DrawTextureRectRegion(logo, title, new(title.Position - panel.Position - LogoBox.Position, title.Size));
        DrawString(ThemeDB.FallbackFont, panel.Position + new Vector2(20, panel.Size.Y - 10), hint,
            fontSize: 9, modulate: selected ? new Color(.88f, .88f, .88f) : new Color(.7f, .7f, .7f));

        var options = panel.End - new Vector2(112, 32);
        DrawTexture(art.Wood.At(selected), options);
        if (selected && _state.OptionsSelected)
            DrawTexture(art.Cursor.Normal, options + new Vector2(2, 0));
    }

    private static TexturePair ReadTexture(Stream stream, ReadOnlySpan<byte> tag, int width, int height, bool rgba)
    {
        using var header = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(5).AsSpan().SequenceEqual(tag) || header.ReadUInt16() != width || header.ReadUInt16() != height)
            throw new InvalidDataException("Invalid selector artwork.");
        using var decoded = new ZLibStream(stream, CompressionMode.Decompress, leaveOpen: true);
        var pixelCount = width * height;
        var stride = rgba ? 4 : 3;
        var pixels = new byte[pixelCount * stride];
        if (rgba)
            decoded.ReadExactly(pixels);
        else
        {
            var colors = new byte[pixelCount * 2];
            decoded.ReadExactly(colors);
            StartupClip.DecodeRgb565(colors, pixels);
        }
        if (decoded.ReadByte() != -1)
            throw new InvalidDataException("Unexpected selector artwork data.");
        var dark = (byte[])pixels.Clone();
        for (var index = 0; index < dark.Length; index += stride)
        {
            var gray = (byte)((pixels[index] * .299f + pixels[index + 1] * .587f + pixels[index + 2] * .114f) * .44f);
            dark[index] = dark[index + 1] = dark[index + 2] = gray;
        }

        using var normalImage = Image.CreateFromData(width, height, false, rgba ? Image.Format.Rgba8 : Image.Format.Rgb8, pixels);
        using var dimImage = Image.CreateFromData(width, height, false, rgba ? Image.Format.Rgba8 : Image.Format.Rgb8, dark);
        return new(ImageTexture.CreateFromImage(normalImage), ImageTexture.CreateFromImage(dimImage));
    }
}
