using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed record StartupSession(StartupSaveDirectory Files, int Slot, StartupFile Profile, GameplayProgress? Resume);

/// <summary>Owns the frontend scene transitions; the same room engine receives both games' landings.</summary>
internal sealed partial class StartupHost : Node2D
{
    private Game _game;
    private string _gameName = null!;
    private Func<string, string, Stream> _open = null!;
    private StartupSaveDirectory _files = null!;
    private Func<string, string, Stream?> _tryOpen = null!;
    private bool _verifyAudio;
    internal event Action<ProloguePresentation, StartupSession>? PlayRequested;

    internal void Initialize(Game game, Func<string, string, Stream> open, Func<string, string, Stream?> tryOpen,
        StartupSaveDirectory files, bool verifyAudio)
    {
        (_game, _open, _tryOpen, _files, _verifyAudio) = (game, open, tryOpen, files, verifyAudio);
        _gameName = game.ToString().ToLowerInvariant();
    }

    private Stream? OpenEffect(byte command) => _tryOpen($"{_gameName}-sound-{command:x2}", "orau");

    private AudioStreamWav? OpenSelectorEffect(byte command)
    {
        var label = (FileMenuSound)command switch { FileMenuSound.Confirm => "confirm", FileMenuSound.Move => "move", _ => null };
        if (label is null)
            return null;
        using var fallback = _tryOpen($"{_gameName}-selector-{label}", "wav");
        return fallback is null ? null : StartupAttractView.LoadSound(fallback);
    }

    private AudioStreamWav? OpenTitleConfirm()
    {
        using var source = OpenEffect((byte)FileMenuSound.Confirm);
        return source is null ? OpenSelectorEffect((byte)FileMenuSound.Confirm) :
            NativeAudioPlayer.CreateStream(NativeSoundClip.Read(source, _game, (byte)FileMenuSound.Confirm));
    }

    private AudioStreamWav? OpenMenuFallback(byte command)
    {
        if (command != FileSelectView.MusicCommand)
            return OpenSelectorEffect(command);
        using var source = _open($"{_gameName}-file-menu", "orms");
        var music = FileMenuMusic.Read(source, _game);
        return NativeAudioPlayer.CreateStream(new(music.LoopStart, music.Pcm));
    }

    public override void _Ready() => Transition(() =>
    {
        var attract = new StartupAttractView { TextureFilter = TextureFilterEnum.Nearest };
        using var titlePack = _tryOpen($"{_gameName}-title", "orav");
        var titleAudio = titlePack is null ? null : new NativeAudioPlayer(_game, new RoomAudio(),
            OpenEffect, _verifyAudio,
            _ => _tryOpen($"{_gameName}-title", "orav"), fallback: OpenSelectorEffect);
        attract.Initialize(_game,
            stage => new StartupClip(_open($"{_gameName}-startup-{(byte)stage}", "orsv"), _game, stage),
            stage => StartupAttractView.LoadSound(_open($"{_gameName}-startup-{(byte)stage}", "wav")),
            titleAudio is null ? OpenTitleConfirm() : null, titleAudio);
        attract.FileSelectRequested += () => OpenFiles(attract);
        AddChild(attract);
    });

    private void OpenFiles(StartupAttractView attract)
    {
        Transition(() =>
        {
            var art = FileMenuArt.Read(_open($"{_gameName}-file-menu", "orfm"));
            var menu = new FileSelectView { TextureFilter = TextureFilterEnum.Nearest };
            var audio = new NativeAudioPlayer(_game, new RoomAudio(), OpenEffect, _verifyAudio,
                id => id == FileSelectView.MusicCommand ? _tryOpen($"{_gameName}-file-menu", "orav") : null,
                id => _tryOpen($"{_gameName}-effect-{id:x2}", "orfx"), OpenMenuFallback);
            menu.Initialize(art, _files, audio);
            menu.LaunchRequested += (slot, file) => OpenPrologue(menu, slot, file);
            AddChild(menu);
            attract.QueueFree();
        });
    }

    private void OpenPrologue(FileSelectView menu, int slot, StartupFile file)
    {
        GameplayProgress? progress;
        try
        {
            progress = _files.Load(slot, file);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            GD.PushWarning(error.Message);
            menu.RejectLaunch();
            return;
        }
        Transition(() =>
        {
            var prefix = $"{_gameName}-prologue-{file.MessageSpeed}";
            var presentation = ProloguePresentation.Read(_open(prefix, "orpr"), _game, file.MessageSpeed);
            var session = new StartupSession(_files, slot, file, progress);
            if (progress is not null)
            {
                menu.QueueFree();
                PlayRequested?.Invoke(presentation with { Landing = progress.Landing }, session);
                return;
            }
            var view = new PrologueView { TextureFilter = TextureFilterEnum.Nearest };
            view.Initialize(presentation,
                part => new StartupClip(_open($"{prefix}-{part}", "orsv"), _game, part),
                part => StartupAttractView.LoadSound(_open($"{prefix}-{part}", "wav")));
            view.PlayRequested += landing => PlayRequested?.Invoke(landing, session);
            AddChild(view);
            menu.QueueFree();
        });
    }

    private void Transition(Action open)
    {
        try
        {
            open();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }
}
