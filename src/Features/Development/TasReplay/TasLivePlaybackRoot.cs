using System.Text;
using System.Text.Json;

namespace Oracles;

/// <summary>Optional presentation host; it never changes the native replay's input or update plan.</summary>
internal partial class TasLivePlaybackRoot : Control
{
    // One GBC LCD interval: 154 scanlines of 456 dots at 4,194,304 Hz.
    private const double DisplayIntervalSeconds = 70224.0 / 4194304;
    private const string Green = TasLiveSlotPanels.Green, Red = TasLiveSlotPanels.Red, Gray = TasLiveSlotPanels.Gray;
    private TasLiveReference? _reference;
    private TasStreamingReference? _stream;
    internal Func<string?>? LiveInput => _stream is null ? null : _stream.ReadPlanRow;
    private GameRoot? _game;
    private SubViewport _clone = null!;
    private TextureRect _original = null!;
    private ImageTexture? _nativeTexture;
    private Label _status = null!;
    private RichTextLabel _romState = null!, _cloneState = null!;
    private RichTextLabel[] _romSlots = null!, _cloneSlots = null!;
    private Button _pauseButton = null!;
    private Button _stepButton = null!;
    private OptionButton _speedSelector = null!;
    private static readonly double[] SpeedMultipliers = [0.25, 0.5, 1, 2, 4, 8];
    private int _speedIndex = 2;
    private double FrameInterval => DisplayIntervalSeconds / SpeedMultipliers[_speedIndex];
    private object? _cloneSnapshot;
    private int _cloneUpdateCount;
    private int _startFrame;
    private int _displayedFrame = -1;
    private int _totalFrames;
    private Image? _queuedNativeImage;
    private JsonElement _queuedNativeState;
    private object? _queuedCloneState;
    private int _queuedFrame, _queuedUpdateCount;
    private double _elapsed = DisplayIntervalSeconds;
    private bool _paused, _step, _finished;
    private bool _closeOnEnd;
    private int _exitCode;

    public override void _Ready()
    {
        BuildWindow();
        try
        {
            var args = OS.GetCmdlineUserArgs();
            _closeOnEnd = args.Contains("--tas-play-close-on-end");
            const string referencePrefix = "--tas-live-native=";
            const string streamPrefix = "--tas-live-stream=";
            const string firstFramePrefix = "--tas-capture-start=";
            string? reference = Array.Find(args, value => value.StartsWith(referencePrefix, StringComparison.Ordinal));
            string? stream = Array.Find(args, value => value.StartsWith(streamPrefix, StringComparison.Ordinal));
            string? first = Array.Find(args, value => value.StartsWith(firstFramePrefix, StringComparison.Ordinal));
            _startFrame = first is null ? 0 : int.Parse(first[firstFramePrefix.Length..]);
            if (stream is not null)
            {
                _stream = new TasStreamingReference(stream[streamPrefix.Length..]);
                _totalFrames = int.MaxValue; // the producer owns the terminal boundary
            }
            else if (reference is not null)
            {
                string directory = reference[referencePrefix.Length..];
                using var metadata = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(directory, "native.meta.json")));
                _totalFrames = metadata.RootElement.GetProperty("frames").GetInt32();
                _reference = new TasLiveReference(directory);
                _reference.SkipTo(_startFrame);
            }
            else throw new ArgumentException("Supply a native streaming command or recorded reference directory.");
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
        window.ContentScaleSize = new Vector2I(2624, 880);
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        window.MinSize = new Vector2I(1000, 600);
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
        _speedSelector = new OptionButton { TooltipText = "Playback speed (+ / -)" };
        foreach (double speed in SpeedMultipliers) _speedSelector.AddItem($"{speed:g}×");
        _speedSelector.Select(_speedIndex);
        _speedSelector.ItemSelected += index => SetSpeed((int)index);
        toolbar.AddChild(_speedSelector);
        var quit = new Button { Text = "Close [Q]" };
        quit.Pressed += Close;
        toolbar.AddChild(quit);
        var games = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        games.AddThemeConstantOverride("separation", 8);
        column.AddChild(games);
        var mono = new SystemFont { FontNames = ["Consolas", "DejaVu Sans Mono", "monospace"] };
        _romSlots = AddSlots(games, "ORIGINAL ROM · 64 SLOTS", mono);
        _original = AddGamePane(games, "ORIGINAL ROM · Gambatte", out _romState, mono);
        var cloneImage = AddGamePane(games, "CLONE · live Godot", out _cloneState, mono);
        _cloneSlots = AddSlots(games, "GODOT CLONE · 64 SLOTS", mono);
        column.AddChild(new Label
        {
            Text = "S special   I item   N interaction   E enemy   P part    |    Coordinates: 8.8 hex    |    RY/RX: radii    CT: type    CM: mode/Link pending damage    DM: damage    R1/R2: related objects    PTR: animation cursor    OF/OB/TB: OAM flags/backup/tile base    |    TM/12/13: target speed/convergence    |    3E: contact flags/packed tile    |    Gray = unknown",
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _clone = new SubViewport
        {
            Size = new Vector2I(TasReplayCapture.Width, TasReplayCapture.Height),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Disable3D = true,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest
        };
        AddChild(_clone);
        cloneImage.Texture = _clone.GetTexture();
    }

    private static RichTextLabel TextPanel(Font font, int size, float width, float height = 0)
    {
        var panel = new RichTextLabel
        {
            CustomMinimumSize = new Vector2(width, height),
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
            BbcodeEnabled = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.Off, MouseFilter = MouseFilterEnum.Ignore
        };
        panel.AddThemeFontOverride("normal_font", font);
        panel.AddThemeFontSizeOverride("normal_font_size", size);
        return panel;
    }

    private static RichTextLabel[] AddSlots(HBoxContainer parent, string title, Font font)
    {
        var side = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        side.SizeFlagsStretchRatio = 1.65f;
        parent.AddChild(side);
        side.AddChild(new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center });
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 6);
        side.AddChild(columns);
        var panels = new[] { TextPanel(font, 9, 488), TextPanel(font, 9, 488) };
        foreach (var panel in panels) columns.AddChild(panel);
        return panels;
    }

    private static TextureRect AddGamePane(HBoxContainer parent, string title, out RichTextLabel state, Font font)
    {
        var pane = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pane.SizeFlagsStretchRatio = 1f;
        parent.AddChild(pane);
        pane.AddChild(new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center });
        var texture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            SizeFlagsVertical = SizeFlags.Fill, CustomMinimumSize = new Vector2(260, 234), MouseFilter = MouseFilterEnum.Ignore
        };
        pane.AddChild(texture);
        state = TextPanel(font, 16, 260, 345);
        state.SizeFlagsVertical = SizeFlags.ExpandFill;
        pane.AddChild(state);
        return texture;
    }

    public override void _Process(double delta)
    {
        if (_finished || _game is null || _paused && !_step) return;
        // Never skip an LCD picture to catch up with the wall clock or add game
        // updates to compensate for host loading. Only present one paint at a time.
        bool seeking = _displayedFrame < 0 && _startFrame > 0;
        bool accelerated = !seeking && !_step && SpeedMultipliers[_speedIndex] > 1;
        int maximumPaints = accelerated ? 16 : 1;
        _elapsed = Math.Min(FrameInterval * Math.Max(2, maximumPaints), _elapsed + delta);
        if (!seeking && !_step && _elapsed < FrameInterval) return;
        bool consumedPaint = false;
        for (int paint = 0; paint < maximumPaints; paint++)
        {
            if (!_game.AdvanceLiveTasFrame(seeking ? 256 : 32, replacePendingPaint: consumedPaint))
            {
                consumedPaint = false;
                break;
            }
            consumedPaint = true;
            _elapsed = Math.Max(0, _elapsed - FrameInterval);
            _step = false;
            if (_elapsed < FrameInterval || _queuedFrame + 1 >= _totalFrames) break;
        }
        if (consumedPaint) PublishQueuedPicture();
    }

    internal void ObserveUpdate(int count, byte held, byte pressed, object snapshot)
    {
        _stream?.ObserveUpdate(count, held, pressed, snapshot);
        _cloneUpdateCount = count;
        _cloneSnapshot = snapshot;
    }

    internal void Present(int frame, int count)
    {
        _queuedNativeImage?.Dispose();
        _queuedNativeImage = _stream is not null ? _stream.ReadFrame(frame, count) : _reference!.ReadFrame(frame, count);
        _queuedNativeState = _stream is not null ? _stream.Snapshot : _reference!.Snapshot;
        _queuedCloneState = _cloneSnapshot;
        _queuedFrame = frame;
        _queuedUpdateCount = count;
    }

    private void PublishQueuedPicture()
    {
        if (_queuedNativeImage is not { } image) return;
        using (image)
        {
            if (_nativeTexture is null)
            {
                _nativeTexture = ImageTexture.CreateFromImage(image);
                _original.Texture = _nativeTexture;
            }
            else _nativeTexture.Update(image);
        }
        _queuedNativeImage = null;
        _displayedFrame = _queuedFrame;
        int count = _queuedUpdateCount;
        _status.Text = $"LCD {_displayedFrame:N0}   ·   updates {count:N0}";
        var clone = _queuedCloneState is null ? default : JsonSerializer.SerializeToElement(_queuedCloneState);
        bool aligned = count == _cloneUpdateCount;
        var native = _queuedNativeState;
        _romState.Text = FormatState(native, clone, aligned, true);
        _cloneState.Text = FormatState(native, clone, aligned, false);
        var left = TasLiveSlotPanels.Format(native, clone, aligned, true);
        var right = TasLiveSlotPanels.Format(native, clone, aligned, false);
        for (int column = 0; column < 2; column++)
        {
            if (_romSlots[column].Text != left[column]) _romSlots[column].Text = left[column];
            if (_cloneSlots[column].Text != right[column]) _cloneSlots[column].Text = right[column];
        }
    }

    internal void UpdateVisualSimilarity()
    {
        using var clone = _clone.GetTexture().GetImage();
        double similarity = _stream is not null ? _stream.VisualSimilarity(clone) : _reference!.VisualSimilarity(clone);
        string status = $"LCD {_displayedFrame:N0}   ·   updates {_cloneUpdateCount:N0}   ·   VIS {similarity:F1}%";
        if (_stream?.Comparison is { ValueKind: JsonValueKind.Object } comparison)
        {
            var slots = comparison.GetProperty("slots");
            status += $"   ·   live checked {comparison.GetProperty("compared").GetInt32():N0}, mismatched {comparison.GetProperty("mismatched_updates").GetInt32():N0}   ·   unknown slots {slots.GetProperty("unknown").GetInt32()}";
            var first = comparison.GetProperty("first_difference");
            if (first.ValueKind == JsonValueKind.Object)
                status += $"   ·   first difference {first.GetProperty("update").GetInt32():N0}";
        }
        _status.Text = status;
    }

    private static string FormatState(JsonElement native, JsonElement clone, bool aligned, bool original)
    {
        var text = new StringBuilder("[b]LAST CONSUMED UPDATE[/b]\n");
        string[] fields = ["group", "room", "x_fixed", "y_fixed", "facing", "link_anim_mode", "link_anim_graphic",
            "link_anim_counter", "health_quarters", "max_health_quarters", "rupees", "equipped_a", "equipped_b",
            "sword_level", "dialogue_open", "dialogue_position", "h_rng1", "h_rng2"];
        string[] names = ["GROUP", "ROOM", "X8.8", "Y8.8", "FACE", "ANIM", "GFX", "TIMER", "HP/4", "MAX/4",
            "RUPEES", "ITEM A", "ITEM B", "SWORD", "TEXT", "BOX", "RNG1", "RNG2"];
        for (int i = 0; i < fields.Length; i++)
        {
            var a = Field(native, fields[i]);
            var b = Field(clone, fields[i]);
            var color = !aligned || a.Mode == "" || a.Mode != b.Mode ? Gray : a.Value == b.Value ? Green : Red;
            text.Append($"[color={color}]{names[i]} {(original ? a.Value : b.Value)}[/color]");
            text.Append(i % 2 == 1 ? "\n" : "   ");
        }
        text.Append("\n[b]HUD[/b]\n");
        var ah = TasLiveSlotPanels.Property(native, "hud");
        var bh = TasLiveSlotPanels.Property(clone, "hud");
        string[] hudFields = ["mode", "updates_enabled", "displayed_health", "displayed_money",
            "key_count", "item_a", "item_b", "layout", "item_a_tiles", "item_b_tiles"];
        string[] hudNames = ["MODE", "TICK", "HP/4", "MONEY", "KEYS", "A", "B", "LAYOUT", "A COUNT", "B COUNT"];
        for (int i = 0; i < hudFields.Length; i++)
        {
            var a = TasLiveSlotPanels.Property(ah, hudFields[i]);
            var b = TasLiveSlotPanels.Property(bh, hudFields[i]);
            var val = original ? a : b;
            text.Append(TasLiveSlotPanels.Color($"{hudNames[i]} {(TasLiveSlotPanels.Known(val) ? val.ToString() : "—")}",
                TasLiveSlotPanels.Compare(a, b, aligned)));
            text.Append(i % 2 == 1 ? "\n" : "   ");
        }
        var contentA = TasLiveSlotPanels.Property(native, "text_content");
        var contentB = TasLiveSlotPanels.Property(clone, "text_content");
        var content = original ? contentA : contentB;
        string digest = TasLiveSlotPanels.Known(content) ? Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(content.GetString()!)))[..8] : "—";
        text.Append(TasLiveSlotPanels.Color($"TEXT CONTENT {digest}", TasLiveSlotPanels.Compare(contentA, contentB, aligned)));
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
            case Key.Equal:
            case Key.KpAdd: SetSpeed(_speedIndex + 1); break;
            case Key.Minus:
            case Key.KpSubtract: SetSpeed(_speedIndex - 1); break;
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
        _elapsed = FrameInterval;
        _pauseButton.Text = _paused ? "Resume [Space]" : "Pause [Space]";
        _stepButton.Disabled = !_paused;
    }

    private void Step()
    {
        if (_paused && !_finished) _step = true;
    }

    private void SetSpeed(int index)
    {
        if (_finished) return;
        _speedIndex = Math.Clamp(index, 0, SpeedMultipliers.Length - 1);
        _speedSelector.Select(_speedIndex);
        _elapsed = FrameInterval;
        // Batched fast-forward retains the native clock and every input row.
        Engine.MaxFps = 120;
    }

    private void Close() => GetTree().Quit(_exitCode);

    internal void Finish(int exitCode, string status)
    {
        // a terminal update can finish the simulation without another LCD paint.
        if (_queuedNativeImage is null && _displayedFrame >= 0)
            _clone.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        PublishQueuedPicture();
        _exitCode = exitCode;
        _finished = true;
        string compared = _stream?.Comparison is { ValueKind: JsonValueKind.Object } comparison
            ? $" · live checked {comparison.GetProperty("compared").GetInt32():N0}, mismatched {comparison.GetProperty("mismatched_updates").GetInt32():N0}, unknown slot observations {comparison.GetProperty("total_slots").GetProperty("unknown").GetInt32():N0}"
            : "";
        _stream?.Dispose();
        _status.Text = $"{status} · LCD {_displayedFrame:N0}{compared}";
        GD.Print($"TAS playback: {_status.Text}");
        _pauseButton.Disabled = true;
        _stepButton.Disabled = true;
        _speedSelector.Disabled = true;
        if (_closeOnEnd) GetTree().Quit(exitCode);
    }

    public override void _ExitTree()
    {
        _queuedNativeImage?.Dispose();
        _reference?.Dispose();
        _stream?.Dispose();
    }
}
