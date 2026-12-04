using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Owns the frontend scene transitions; the same room engine receives both games' landings.</summary>
internal sealed partial class StartupHost : Node2D
{
    private Game _game;
    private string _gameName = null!;
    private Func<string, string, Stream> _open = null!;
    private IStartupFiles _files = null!;
    internal event Action<ProloguePresentation, StartupFile>? PlayRequested;

    internal void Initialize(Game game, Func<string, string, Stream> open, IStartupFiles files)
    {
        (_game, _open, _files) = (game, open, files);
        _gameName = game.ToString().ToLowerInvariant();
    }

    public override void _Ready() => Transition(() =>
    {
        var attract = new StartupAttractView { TextureFilter = TextureFilterEnum.Nearest };
        attract.Initialize(_game,
            stage => new StartupClip(_open($"{_gameName}-startup-{(byte)stage}", "orsv"), _game, stage),
            stage => StartupAttractView.LoadSound(_open($"{_gameName}-startup-{(byte)stage}", "wav")));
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
            menu.Initialize(art, _files, music);
            menu.LaunchRequested += (_, file) => OpenPrologue(menu, file);
            AddChild(menu);
            attract.QueueFree();
        });
    }

    private void OpenPrologue(FileSelectView menu, StartupFile file)
    {
        Transition(() =>
        {
            var prefix = $"{_gameName}-prologue-{file.MessageSpeed}";
            var presentation = ProloguePresentation.Read(_open(prefix, "orpr"), _game, file.MessageSpeed);
            var view = new PrologueView { TextureFilter = TextureFilterEnum.Nearest };
            view.Initialize(presentation,
                part => new StartupClip(_open($"{prefix}-{part}", "orsv"), _game, part),
                part => StartupAttractView.LoadSound(_open($"{prefix}-{part}", "wav")));
            view.PlayRequested += landing => PlayRequested?.Invoke(landing, file);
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
