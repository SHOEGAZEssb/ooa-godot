using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed partial class FileSelectView : Node2D
{
    private FileSelection _menu = null!;
    private FileMenuComposer _composer = null!;
    private ImageTexture? _texture;
    private double _updates;
    private bool _acceptInput;
    private string? _lastFrame;
    private bool _finished;
    internal event Action<int, StartupFile>? LaunchRequested;

    internal void Initialize(FileMenuArt art, IStartupFiles files)
    {
        _menu = new(files);
        _composer = new(art);
    }

    public override void _Ready() => Redraw();

    public override void _Process(double delta)
    {
        if (_finished)
            return;
        _updates += Math.Min(delta, 0.1) * StartupAttract.UpdatesPerSecond;
        var input = SampleInput();
        // A held Start that dismissed the title isn't a second press in the menu.
        if (!_acceptInput)
        {
            _acceptInput = input == FrontendInput.None;
            input = FrontendInput.None;
        }
        try
        {
            while (_updates >= 1)
            {
                _updates--;
                _menu.Tick(input);
                if (_menu.UnavailableAction != UnavailableFileAction.None)
                    GD.Print($"ORACLE_FILE_OPTION_UNAVAILABLE {_menu.UnavailableAction}");
                if (_menu.LaunchRequested is { } file)
                {
                    _finished = true;
                    GD.Print($"ORACLE_FILE_LAUNCH slot={_menu.SelectedSlot + 1} speed={file.MessageSpeed + 1}");
                    LaunchRequested?.Invoke(_menu.SelectedSlot, file);
                    break;
                }
            }
            Redraw();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _finished = true;
            GD.PushError($"Could not access a clean-room save slot: {error.Message}");
        }
    }

    internal static FrontendInput SampleInput()
    {
        var input = FrontendInput.None;
        if (Input.IsActionPressed("oracle_a") || Joy(JoyButton.A)) input |= FrontendInput.A;
        if (Input.IsPhysicalKeyPressed(Key.X) || Joy(JoyButton.B)) input |= FrontendInput.B;
        if (Input.IsPhysicalKeyPressed(Key.Shift) || Joy(JoyButton.Back)) input |= FrontendInput.Select;
        if (Input.IsActionPressed("oracle_start")) input |= FrontendInput.Start;
        if (Input.IsActionPressed("ui_up")) input |= FrontendInput.Up;
        if (Input.IsActionPressed("ui_down")) input |= FrontendInput.Down;
        if (Input.IsActionPressed("ui_left")) input |= FrontendInput.Left;
        if (Input.IsActionPressed("ui_right")) input |= FrontendInput.Right;
        return input;
    }

    private static bool Joy(JoyButton button) => Input.GetConnectedJoypads().Any(id => Input.IsJoyButtonPressed(id, button));

    private void Redraw()
    {
        StartupFile?[] files = [_menu.FileAt(0), _menu.FileAt(1), _menu.FileAt(2)];
        var state = $"{_menu.Screen}:{_menu.Selection}:{_menu.NameColumn}:{_menu.NameRow}:{_menu.NameOffset}:{_menu.LowerChoice}:{_menu.MessageSpeed}:{_menu.FadeUpdate / 8}:{new string(_menu.Name)}:{files[0]}:{files[1]}:{files[2]}";
        if (state == _lastFrame)
            return;
        if (_lastFrame is null || !_lastFrame.StartsWith(_menu.Screen + ":", StringComparison.Ordinal))
            GD.Print($"ORACLE_FILE_MENU {_menu.Screen}");
        _lastFrame = state;
        var pixels = _composer.Draw(_menu, files);
        using var buffer = Image.CreateFromData(StartupClip.Width, StartupClip.Height, false, Image.Format.Rgb8, pixels);
        if (_texture is null)
            _texture = ImageTexture.CreateFromImage(buffer);
        else
            _texture.Update(buffer);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, 256, 208), Colors.Black);
        if (_texture is not null)
            DrawTexture(_texture, new Vector2(48, 32));
    }
}
