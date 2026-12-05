using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Owns the frontend scene transitions; the same room engine receives both games' landings.</summary>
internal sealed partial class StartupHost : Node2D
{
    private Game _game;
    private string _gameName = null!;
    private Func<string, string, Stream> _open = null!;
    private StartupSaveDirectory _files = null!;
    private Func<string, string, Stream?> _tryOpen = null!;
    private bool _verifyAudio;
    private NativeAudioPlayer? _prologueAudio;
    internal Func<ProloguePresentation, GameplaySession, NativeAudioPlayer?, OpeningScenePreparation?, Action?>? PreparePlay { get; set; }

    internal void Initialize(Game game, Func<string, string, Stream> open, Func<string, string, Stream?> tryOpen,
        StartupSaveDirectory files, bool verifyAudio)
    {
        if (files.Game != game)
            throw new ArgumentException("The startup slot directory belongs to a different game.", nameof(files));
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
        var repeatName = $"{_gameName}-startup-repeat-logo";
        using var repeatClip = _tryOpen(repeatName, "orsv");
        using var repeatSound = _tryOpen(repeatName, "wav");
        var hasRepeatLogo = repeatClip is not null && repeatSound is not null;
        string AssetName(StartupStage stage, bool repeating) =>
            repeating && stage == StartupStage.Logo && hasRepeatLogo ? repeatName : $"{_gameName}-startup-{(byte)stage}";
        attract.Initialize(_game,
            (stage, repeating) => new StartupClip(_open(AssetName(stage, repeating), "orsv"), _game, stage),
            (stage, repeating) => StartupAttractView.LoadSound(_open(AssetName(stage, repeating), "wav")),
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
        GameplaySession session;
        try
        {
            session = _files.OpenSession(slot, file);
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
            if (session.Resume is { } progress)
            {
                menu.QueueFree();
                PreparePlay?.Invoke(presentation with { Landing = progress.Landing }, session, null, null)?.Invoke();
                return;
            }
            using var audioPack = _tryOpen(prefix, "orpa");
            var timeline = audioPack is null ? null : PrologueAudio.Read(audioPack, _game, file.MessageSpeed, presentation.SegmentCount);
            var missingSounds = timeline?.SoundAssets.Where(command => !HasSound(command)).ToArray() ?? [];
            if (timeline is not null && missingSounds.Length == 0)
            {
                var open = _tryOpen;
                var gameName = _gameName;
                _prologueAudio = new(_game, session.Audio, id => open($"{gameName}-sound-{id:x2}", "orau"), _verifyAudio,
                    id => open($"{gameName}-music-{id:x2}", "orav"),
                    id => open($"{gameName}-effect-{id:x2}", "orfx"));
                // Remain in the tree until the playable room relinquishes the same mixer.
                GetParent().AddChild(_prologueAudio);
            }
            else if (missingSounds.Length != 0)
            {
                var files = string.Join(", ", missingSounds.Select(id => $"{_gameName}-sound-{id:x2}.orau"));
                GD.PushWarning($"Using the recorded prologue audio because these generated sound packs are missing: {files}.");
            }

            var view = new PrologueView { TextureFilter = TextureFilterEnum.Nearest };
            view.Initialize(presentation,
                part => new StartupClip(_open($"{prefix}-{part}", "orsv"), _game, part),
                part => StartupAttractView.LoadSound(_open($"{prefix}-{part}", "wav")), timeline, _prologueAudio);
            var scene = new OpeningScenePreparation(_game, file, _tryOpen);
            // The file menu has already faded to white. Build the first room
            // before starting the timed prologue, not while its score is playing.
            var activate = PreparePlay?.Invoke(presentation, session, _prologueAudio, scene);
            view.PlayRequested += _ =>
            {
                if (activate is null)
                    return;
                _prologueAudio = null;
                activate();
            };
            AddChild(view);
            menu.QueueFree();
        });
    }

    private bool HasSound(byte command)
    {
        using var source = OpenEffect(command);
        return source is not null;
    }

    public override void _ExitTree() => _prologueAudio?.QueueFree();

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
