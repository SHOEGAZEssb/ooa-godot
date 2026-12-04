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
    private Func<FileMenuSound, AudioStreamWav?> _openSound = null!;
    internal event Action<ProloguePresentation, StartupSession>? PlayRequested;

    internal void Initialize(Game game, Func<string, string, Stream> open, StartupSaveDirectory files,
        Func<FileMenuSound, AudioStreamWav?> openSound)
    {
        (_game, _open, _files, _openSound) = (game, open, files, openSound);
        _gameName = game.ToString().ToLowerInvariant();
    }

    public override void _Ready() => Transition(() =>
    {
        var attract = new StartupAttractView { TextureFilter = TextureFilterEnum.Nearest };
        attract.Initialize(_game,
            stage => new StartupClip(_open($"{_gameName}-startup-{(byte)stage}", "orsv"), _game, stage),
            stage => StartupAttractView.LoadSound(_open($"{_gameName}-startup-{(byte)stage}", "wav")),
            _openSound(FileMenuSound.Confirm));
        attract.FileSelectRequested += () => OpenFiles(attract);
        AddChild(attract);
    });

    private void OpenFiles(StartupAttractView attract)
    {
        Transition(() =>
        {
            var art = FileMenuArt.Read(_open($"{_gameName}-file-menu", "orfm"));
            var menu = new FileSelectView { TextureFilter = TextureFilterEnum.Nearest };
            var music = FileMenuMusic.Read(_open($"{_gameName}-file-menu", "orms"), _game);
            menu.Initialize(art, _files, music, _openSound);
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
