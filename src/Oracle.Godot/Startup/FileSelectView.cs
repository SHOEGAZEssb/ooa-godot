using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed partial class FileSelectView : Node2D
{
    private FileSelection _menu = null!;
    private FileMenuComposer _composer = null!;
    private ImageTexture? _texture;
    private AudioStreamPlayer _audio = null!;
    private FileMenuMusic _music = null!;
    private readonly AudioStreamPlayer _cue = new();
    private readonly Dictionary<FileMenuSound, AudioStreamWav?> _cues = [];
    private double _updates;
    private int _whiteUpdates = 12;
    private bool _acceptInput;
    private string? _lastFrame;
    private bool _finished;
    internal event Action<int, StartupFile>? LaunchRequested;

    internal void Initialize(FileMenuArt art, IStartupFiles files, FileMenuMusic music,
        Func<FileMenuSound, AudioStreamWav?> openSound)
    {
        _menu = new(files, supportsErase: art.SupportsErase);
        _composer = new(art);
        _music = music;
        foreach (var sound in Enum.GetValues<FileMenuSound>().Where(sound => sound != FileMenuSound.None))
            _cues.Add(sound, openSound(sound));
    }

    public override void _Ready()
    {
        _audio = new AudioStreamPlayer
        {
            Stream = new AudioStreamWav
            {
                MixRate = FileMenuMusic.SampleRate,
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                Stereo = true,
                Data = _music.Pcm,
                LoopMode = AudioStreamWav.LoopModeEnum.Forward,
                LoopBegin = _music.LoopStart,
                LoopEnd = _music.Samples,
            },
        };
        AddChild(_audio);
        AddChild(_cue);
        _audio.Play();
        GD.Print($"ORACLE_FILE_MUSIC loop={_music.LoopStart}..{_music.Samples}");
        Redraw();
    }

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
                if (_whiteUpdates > 0)
                {
                    if (--_whiteUpdates == 0)
                        Redraw();
                    continue;
                }
                _menu.Tick(input);
                if (_cues.GetValueOrDefault(_menu.Sound) is { } clip)
                {
                    _cue.Stream = clip;
                    _cue.Play();
                    GD.Print($"ORACLE_FILE_SOUND command=${(byte)_menu.Sound:x2}");
                }
                if (_menu.UnavailableAction != UnavailableFileAction.None)
                    GD.Print($"ORACLE_FILE_OPTION_UNAVAILABLE {_menu.UnavailableAction}");
                if (_menu.CopiedSlots is { } copy)
                    GD.Print($"ORACLE_FILE_COPIED source={copy.Source + 1} target={copy.Destination + 1}");
                if (_menu.ErasedSlot is { } erased)
                    GD.Print($"ORACLE_FILE_ERASED slot={erased + 1}");
                if (_menu.LaunchRequested is { } file)
                {
                    _finished = true;
                    _audio.Stop();
                    GD.Print($"ORACLE_FILE_LAUNCH slot={_menu.SelectedSlot + 1} speed={file.MessageSpeed + 1}");
                    LaunchRequested?.Invoke(_menu.SelectedSlot, file);
                    break;
                }
            }
            Redraw();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            _finished = true;
            _audio.Stop();
            GD.PushError($"Could not access a clean-room save slot: {error.Message}");
        }
    }

    internal void RejectLaunch()
    {
        _menu.RejectLaunch();
        _finished = false;
        _acceptInput = false;
        _audio.Play();
        Redraw();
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
        if (_whiteUpdates > 0)
            return;
        StartupFile?[] files = [_menu.FileAt(0), _menu.FileAt(1), _menu.FileAt(2)];
        var state = $"{_menu.Screen}:{_menu.Selection}:{_menu.CopySourceSlot}:{_menu.EraseDisplayedQuarters}:{_menu.NameColumn}:{_menu.NameRow}:{_menu.NameOffset}:{_menu.LowerChoice}:{_menu.MessageSpeed}:{_menu.FadeUpdate / 8}:{new string(_menu.Name)}:{files[0]}:{files[1]}:{files[2]}";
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
        DrawRect(HandheldDisplay.Bounds, Colors.Black);
        if (_whiteUpdates > 0)
            DrawRect(HandheldDisplay.Bounds, Colors.White);
        else if (_texture is not null)
            DrawTexture(_texture, Vector2.Zero);
    }
}
