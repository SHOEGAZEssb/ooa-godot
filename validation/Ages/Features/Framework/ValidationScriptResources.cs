using System.Reflection;

namespace Oracles;

// retain class metadata, never instances of gameplay owners. Otherwise freeing
// the last node of a type between synchronous resets can unload its C# Script
// and repeat native script registration, property/signal dictionaries and their
// finalization on the next construction. This cache belongs to one worker.
internal sealed class ValidationScriptResources : IDisposable
{
    internal static IReadOnlyList<string> TemplatePaths { get; } =
    [
        "res://scenes/launcher/boot_loading.tscn",
        "res://scenes/launcher/game_select.tscn",
        AgesGameplaySceneResource.ScenePath,
        "res://scenes/seasons/gameplay.tscn",
        "res://scenes/seasons/din_opening.tscn"
    ];

    private readonly List<Script> _scripts = [];
    private readonly List<PackedScene> _templates = [];

    internal ValidationScriptResources()
    {
        try
        {
            foreach (string path in new[] { typeof(GameRoot).Assembly, typeof(ValidationRoot).Assembly }
                .SelectMany(assembly => assembly.GetTypes())
                .Where(type => typeof(GodotObject).IsAssignableFrom(type))
                .Select(type => type.GetCustomAttribute<ScriptPathAttribute>(inherit: false)?.Path)
                .OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                _scripts.Add(ResourceLoader.Load<Script>(path) ??
                    throw new InvalidOperationException($"Cannot retain validation script resource '{path}'."));
            }
            // a new root can load the same cached native scene while its old C# wrapper
            // is awaiting finalization. Keep one wrapper per template until worker shutdown.
            foreach (string path in TemplatePaths)
                _templates.Add(ResourceLoader.Load<PackedScene>(path) ??
                    throw new InvalidOperationException($"Cannot retain validation scene resource '{path}'."));
            GD.Print($"VALIDATION_SCRIPT_RESOURCES retained={_scripts.Count}");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (PackedScene scene in _templates) scene.Dispose();
        _templates.Clear();
        foreach (Script script in _scripts) script.Dispose();
        _scripts.Clear();
    }
}
