using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Reads the later opening scene while the prologue runs; all texture creation stays in the room view.</summary>
internal sealed class OpeningScenePreparation
{
    internal sealed record Scene(RoomPresentation Script, IReadOnlyDictionary<ushort, NativeTextbox> Text,
        SceneLightningArtwork? Lightning, IReadOnlyList<StageBackdrop> Backdrops);

    private readonly Task<Scene?> _pending;
    private Action<byte>? _playSound;

    // open reads independent pack streams; no scene nodes or shared Godot resources are used by the task.
    internal OpeningScenePreparation(Game game, StartupFile profile, Func<string, string, Stream?> open) =>
        _pending = Task.Run(() => Read(game, profile, open, command => _playSound?.Invoke(command)));

    internal bool IsReady => _pending.IsCompletedSuccessfully;

    internal Scene? Take(Action<byte> playSound)
    {
        var scene = _pending.GetAwaiter().GetResult();
        _playSound = playSound;
        return scene;
    }

    private static Scene? Read(Game game, StartupFile profile, Func<string, string, Stream?> open, Action<byte> playSound)
    {
        var gameName = game.ToString().ToLowerInvariant();
        using var script = open(gameName, "orcp");
        if (script is null)
            return null;

        var scene = RoomPresentation.Read(script, game);
        var dialogue = new StoryDialogueReader(game, profile.Name, profile.MessageSpeed, open, playSound);
        var lines = scene.TextIds.ToDictionary(line => line, line => dialogue.Read(line)
            ?? throw new InvalidDataException($"Missing native scene text ${line:x4}."));
        using var lightningBytes = open(gameName, "orlt");
        var lightning = lightningBytes is null ? null : SceneLightningArtwork.Read(lightningBytes, game);
        var backdrops = new StageBackdrop[scene.BackdropCount];
        for (var index = 0; index < backdrops.Length; index++)
        {
            var name = $"{gameName}-stage-{scene.Room.Group:x2}{scene.Room.Index:x2}-{index:x2}";
            using var source = open(name, "orsb") ?? throw new InvalidDataException($"Missing native backdrop {name}.orsb.");
            backdrops[index] = StageBackdrop.Read(source);
        }
        return new(scene, lines, lightning, backdrops);
    }
}
