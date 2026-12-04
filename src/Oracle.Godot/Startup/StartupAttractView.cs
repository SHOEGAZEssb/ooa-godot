using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Original handheld presentation on the shared startup clock.</summary>
internal sealed partial class StartupAttractView : Node2D
{
    private readonly byte[] _rgb = new byte[StartupClip.Width * StartupClip.Height * 3];
    private readonly Dictionary<StartupStage, int> _lengths = [];
    private Func<StartupStage, StartupClip> _open = null!;
    private Func<StartupStage, AudioStreamWav> _sound = null!;
    private StartupAttract _flow = null!;
    private StartupClip? _active;
    private ImageTexture? _texture;
    private AudioStreamPlayer? _audio;
    private AudioStreamPlayer? _confirmAudio;
    private AudioStreamWav? _confirm;
    private double _updates;
    private bool _loggedEnd;
    private int _handoffUpdate;
    internal event Action? FileSelectRequested;

    internal void Initialize(Game game, Func<StartupStage, StartupClip> open, Func<StartupStage, AudioStreamWav> sound,
        AudioStreamWav? confirm)
    {
        (_open, _sound, _confirm) = (open, sound, confirm);
        foreach (var stage in Enum.GetValues<StartupStage>())
        {
            using var clip = open(stage);
            _lengths.Add(stage, clip.Length);
        }
        _flow = new(stage => _lengths[stage], titleInputUpdate: 9);
        Name = $"{game}Startup";
    }

    public override void _Ready()
    {
        var start = new StringName("oracle_start");
        if (!InputMap.HasAction(start))
        {
            InputMap.AddAction(start);
            InputMap.ActionAddEvent(start, new InputEventKey { PhysicalKeycode = Key.Enter });
            InputMap.ActionAddEvent(start, new InputEventJoypadButton { ButtonIndex = JoyButton.Start });
        }
        _audio = new AudioStreamPlayer();
        AddChild(_audio);
        _confirmAudio = new AudioStreamPlayer { Stream = _confirm };
        AddChild(_confirmAudio);
        OpenStage();
    }

    private void OpenStage()
    {
        _active?.Dispose();
        _active = _open(_flow.Stage);
        _audio!.Stream = _sound(_flow.Stage);
        _audio.VolumeDb = 0;
        _audio.Play();
        GD.Print($"ORACLE_STARTUP_STAGE {_flow.Stage}");
        DrawFrame();
    }

    public override void _Process(double delta)
    {
        _updates += Math.Min(delta, 0.1) * StartupAttract.UpdatesPerSecond;
        var start = Input.IsActionPressed("oracle_start");
        while (_updates >= 1)
        {
            _updates--;
            var stage = _flow.Stage;
            _flow.Tick(start);
            if (_flow.FileSelectRequested)
            {
                if (_loggedEnd)
                    return;
                if (_handoffUpdate == 0)
                {
                    if (_confirmAudio is { Stream: not null } confirmation)
                        confirmation.Play();
                    GD.Print($"ORACLE_STARTUP_TITLE_CONFIRM playing={_confirmAudio?.Playing == true}");
                }
                if (_handoffUpdate < StartupAttract.FileMenuHandoffUpdates)
                    RenderFileSelectFade(_handoffUpdate++);
                else
                {
                    _loggedEnd = true;
                    _audio?.Stop();
                    GD.Print("ORACLE_STARTUP_FILE_SELECT_REQUESTED");
                    FileSelectRequested?.Invoke();
                    return;
                }
                continue;
            }
            if (_flow.Stage != stage)
                OpenStage();
            else
                DrawFrame();
        }
    }

    private void DrawFrame()
    {
        if (_active is null || !_active.Advance())
            return;
        _active.CopyRgb(_rgb);
        UpdateTexture();
    }

    private void RenderFileSelectFade(int update)
    {
        if (_active is null)
            return;
        _active.CopyRgb(_rgb);
        // The native white fade adds to each palette component independently
        // and saturates it, rather than blending each colour into white.
        var (white, masterLevel) = StartupAttract.FileMenuFadeAt(update);
        var amount = (white << 3) | (white >> 2);
        for (var i = 0; i < _rgb.Length; i++)
            _rgb[i] = (byte)Math.Min(255, _rgb[i] + amount);
        var volume = (masterLevel + 1) / 8f;
        if (_audio is not null)
            _audio.VolumeLinear = volume;
        if (_confirmAudio is not null)
            _confirmAudio.VolumeLinear = volume;
        UpdateTexture();
    }

    private void UpdateTexture()
    {
        using var buffer = Image.CreateFromData(StartupClip.Width, StartupClip.Height, false, Image.Format.Rgb8, _rgb);
        if (_texture is null)
            _texture = ImageTexture.CreateFromImage(buffer);
        else
            _texture.Update(buffer);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(HandheldDisplay.Bounds, Colors.Black);
        if (_texture is not null)
            DrawTexture(_texture, Vector2.Zero);
    }

    public override void _ExitTree() => _active?.Dispose();

    internal static AudioStreamWav LoadSound(Stream source)
    {
        using (source)
        using (var wav = new BinaryReader(source))
        {
            if (!wav.ReadBytes(4).AsSpan().SequenceEqual("RIFF"u8))
                throw new InvalidDataException("Invalid Oracle startup audio.");
            var size = wav.ReadInt32();
            if (!wav.ReadBytes(8).AsSpan().SequenceEqual("WAVEfmt "u8) || wav.ReadUInt32() != 16 ||
                wav.ReadUInt16() != 1 || wav.ReadUInt16() != 2 || wav.ReadUInt32() != 32768 ||
                wav.ReadUInt32() != 131072 || wav.ReadUInt16() != 4 || wav.ReadUInt16() != 16 ||
                !wav.ReadBytes(4).AsSpan().SequenceEqual("data"u8))
                throw new InvalidDataException("Invalid Oracle startup audio format.");
            var count = wav.ReadInt32();
            if (count is <= 0 or > 25000000 || (count & 3) != 0 || size != count + 36)
                throw new InvalidDataException("Invalid Oracle startup audio length.");
            var samples = wav.ReadBytes(count);
            if (samples.Length != count || source.ReadByte() != -1)
                throw new InvalidDataException("Invalid Oracle startup audio payload.");
            return new AudioStreamWav { MixRate = 32768, Format = AudioStreamWav.FormatEnum.Format16Bits, Stereo = true, Data = samples };
        }
    }
}
