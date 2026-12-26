using System.Text;
using System.Text.Json;

namespace Oracles;

/// <summary>Optional presentation host; it never changes the native replay's input or update plan.</summary>
internal partial class TasLivePlaybackRoot : Control
{
    // One GBC LCD interval: 154 scanlines of 456 dots at 4,194,304 Hz.
    private const double DisplayIntervalSeconds = 70224.0 / 4194304;
    private static readonly Color Match = new("89e5c4"), Difference = new("ff8080"), Unknown = new("aab3c4");
    private TasLiveReference? _reference;
    private GameRoot? _game;
    private SubViewport _clone = null!;
    private TextureRect _original = null!;
    private ImageTexture? _nativeTexture;
    private Label _status = null!;
    private RichTextLabel _state = null!;
    private Button _pauseButton = null!;
    private Button _stepButton = null!;
    private object? _cloneSnapshot;
    private int _cloneUpdateCount;
    private int _startFrame;
    private int _displayedFrame = -1;
    private double _elapsed = DisplayIntervalSeconds;
    private bool _paused, _step, _finished;
    private int _exitCode;

    public override void _Ready()
    {
        BuildWindow();
        try
        {
            var args = OS.GetCmdlineUserArgs();
            const string referencePrefix = "--tas-live-native=";
            const string firstFramePrefix = "--tas-capture-start=";
            string reference = Array.Find(args, value => value.StartsWith(referencePrefix, StringComparison.Ordinal))
                ?? throw new ArgumentException("Supply a native reference directory.");
            string? first = Array.Find(args, value => value.StartsWith(firstFramePrefix, StringComparison.Ordinal));
            _startFrame = first is null ? 0 : int.Parse(first[firstFramePrefix.Length..]);
            _reference = new TasLiveReference(reference[referencePrefix.Length..]);
            _reference.SkipTo(_startFrame);
            _game = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<GameRoot>();
            _game.AttachTasLivePlayback(this);
            _status.Text = _startFrame == 0 ? "Starting cold-boot replay…" : $"Replaying from boot to frame {_startFrame:N0}…";
            _clone.AddChild(_game);
        }
        catch (Exception exception)
        {
            GD.PushError($"TAS live playback: {exception}");
            Finish(1, exception.Message);
        }
    }

    private void BuildWindow()
    {
        var window = GetWindow();
        window.Title = "Oracle TAS | ROM vs clone";
        window.ContentScaleSize = new Vector2I(800, 570);
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        window.MinSize = new Vector2I(640, 450);
        Engine.MaxFps = 120;

        var background = new ColorRect { Color = new Color("171b25"), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(background);
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var margin = new MarginContainer();
        AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string edge in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride("margin_" + edge, 12);
        var column = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);
        var toolbar = new HBoxContainer();
        column.AddChild(toolbar);
        _status = new Label { Text = "Preparing…", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        toolbar.AddChild(_status);
        _pauseButton = new Button { Text = "Pause [Space]" };
        _pauseButton.Pressed += TogglePause;
        toolbar.AddChild(_pauseButton);
        _stepButton = new Button { Text = "Step [S]", Disabled = true };
        _stepButton.Pressed += Step;
        toolbar.AddChild(_stepButton);
        var quit = new Button { Text = "Close [Q]" };
        quit.Pressed += Close;
        toolbar.AddChild(quit);
        var games = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        games.AddThemeConstantOverride("separation", 12);
        column.AddChild(games);
        _original = AddGamePane(games, "ORIGINAL ROM · Gambatte");
        var cloneImage = AddGamePane(games, "CLONE · live Godot");
        _clone = new SubViewport
        {
            Size = new Vector2I(TasReplayCapture.Width, TasReplayCapture.Height),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Disable3D = true,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest
        };
        AddChild(_clone);
        cloneImage.Texture = _clone.GetTexture();
        _state = new RichTextLabel
        {
            CustomMinimumSize = new Vector2(0, 170),
            BbcodeEnabled = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore
        };
        _state.AddThemeFontSizeOverride("normal_font_size", 15);
        column.AddChild(_state);
    }

    private static TextureRect AddGamePane(HBoxContainer parent, string title)
    {
        var pane = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        parent.AddChild(pane);
        pane.AddChild(new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center });
        var texture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore
        };
        pane.AddChild(texture);
        return texture;
    }

    public override void _Process(double delta)
    {
        if (_finished || _game is null || _paused && !_step) return;
        // Never skip an LCD picture to catch up with the wall clock or add game
        // updates to compensate for host loading. Only present one paint at a time.
        bool seeking = _displayedFrame < 0 && _startFrame > 0;
        _elapsed = Math.Min(DisplayIntervalSeconds * 2, _elapsed + delta);
        if (!seeking && !_step && _elapsed < DisplayIntervalSeconds) return;
        if (_game.AdvanceLiveTasFrame(seeking ? 256 : 32))
        {
            _elapsed = Math.Max(0, _elapsed - DisplayIntervalSeconds);
            _step = false;
        }
    }

    internal void ObserveUpdate(int count, object snapshot)
    {
        _cloneUpdateCount = count;
        _cloneSnapshot = snapshot;
    }

    internal void Present(int frame, int count)
    {
        using var image = _reference!.ReadFrame(frame, count);
        if (_nativeTexture is null)
        {
            _nativeTexture = ImageTexture.CreateFromImage(image);
            _original.Texture = _nativeTexture;
        }
        else _nativeTexture.Update(image);
        _displayedFrame = frame;
        _status.Text = $"LCD {frame:N0}   ·   updates {count:N0}";
        var clone = _cloneSnapshot is null ? default : JsonSerializer.SerializeToElement(_cloneSnapshot);
        _state.Text = FormatState(_reference.Snapshot, clone, count == _cloneUpdateCount);
    }

    internal void UpdateVisualSimilarity()
    {
        using var clone = _clone.GetTexture().GetImage();
        double similarity = _reference!.VisualSimilarity(clone);
        _status.Text = $"LCD {_displayedFrame:N0}   ·   updates {_cloneUpdateCount:N0}   ·   VIS {similarity:F1}%";
    }

    private static string FormatState(JsonElement native, JsonElement clone, bool aligned)
    {
        var text = new StringBuilder("[b]Last consumed update entry[/b]  ·  ROM / clone  ·  [color=#89e5c4]match[/color]  [color=#ff8080]difference[/color]  [color=#aab3c4]unknown[/color]\n");
        string[] fields = ["group", "room", "x_fixed", "y_fixed", "facing", "link_anim_mode", "link_anim_graphic",
            "link_anim_counter", "health_quarters", "max_health_quarters", "rupees", "equipped_a", "equipped_b",
            "sword_level", "dialogue_open", "dialogue_position", "h_rng1", "h_rng2"];
        string[] names = ["GROUP", "ROOM", "X8.8", "Y8.8", "FACE", "ANIM", "GFX", "TIMER", "HP/4", "MAX/4",
            "RUPEES", "ITEM A", "ITEM B", "SWORD", "TEXT", "BOX", "RNG1", "RNG2"];
        for (int i = 0; i < fields.Length; i++)
        {
            var a = Field(native, fields[i]);
            var b = Field(clone, fields[i]);
            var color = !aligned || a.Mode == "" || a.Mode != b.Mode ? Unknown : a.Value == b.Value ? Match : Difference;
            text.Append($"[color=#{color.ToHtml(false)}]{names[i]} {a.Value}/{b.Value}[/color]");
            text.Append(i % 3 == 2 ? "\n" : "     ");
        }
        return text.ToString();
    }

    private static (string Mode, string Value) Field(JsonElement state, string field)
    {
        if (state.ValueKind != JsonValueKind.Object) return ("", "—");
        string mode = field.StartsWith("h_rng", StringComparison.Ordinal) ? "rng" : "gameplay";
        if (state.TryGetProperty(mode, out var owner) && owner.ValueKind == JsonValueKind.Object &&
            owner.TryGetProperty(field, out var value) && value.ValueKind != JsonValueKind.Null)
            return (mode, FormatValue(field, value));
        if ((field == "dialogue_open" || field == "dialogue_position") &&
            state.TryGetProperty("prologue_" + field, out var prologue) && prologue.ValueKind != JsonValueKind.Null)
            return ("prologue", FormatValue(field, prologue));
        return ("", "—");
    }

    private static string FormatValue(string field, JsonElement value) =>
        value.ValueKind == JsonValueKind.Number &&
        field is not ("rupees" or "health_quarters" or "max_health_quarters" or "sword_level")
            ? value.GetInt32().ToString(field.EndsWith("_fixed", StringComparison.Ordinal) ? "X4" : "X2")
            : value.ToString();

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.PhysicalKeycode)
        {
            case Key.Space: TogglePause(); break;
            case Key.S: Step(); break;
            case Key.Q:
            case Key.Escape: Close(); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void TogglePause()
    {
        if (_finished) return;
        _paused = !_paused;
        _step = false;
        _elapsed = DisplayIntervalSeconds;
        _pauseButton.Text = _paused ? "Resume [Space]" : "Pause [Space]";
        _stepButton.Disabled = !_paused;
    }

    private void Step()
    {
        if (_paused && !_finished) _step = true;
    }

    private void Close() => GetTree().Quit(_exitCode);

    internal void Finish(int exitCode, string status)
    {
        _exitCode = exitCode;
        _finished = true;
        _status.Text = $"{status} · LCD {_displayedFrame:N0}";
        _pauseButton.Disabled = true;
        _stepButton.Disabled = true;
    }

    public override void _ExitTree() => _reference?.Dispose();
}
