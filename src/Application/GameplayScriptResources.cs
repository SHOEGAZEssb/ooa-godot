using System.Diagnostics;
using System.Reflection;

namespace Oracles;

// retain CSharpScript resources to warm Godot's native bridge. Only two presenters also need construction.
internal sealed class GameplayScriptResources
{
    private readonly Dictionary<string, CSharpScript> _scripts = new(StringComparer.Ordinal);
    private readonly HashSet<Type> _preparedConstructors = new();

    internal IEnumerable<bool> Prepare()
    {
        foreach (string path in typeof(GameRoot).Assembly.GetTypes()
            .Where(type => typeof(Node).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters)
            .Select(type => type.GetCustomAttribute<ScriptPathAttribute>(inherit: false)?.Path)
            .OfType<string>().Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal))
        {
            if (_scripts.ContainsKey(path)) continue;
            long started = Stopwatch.GetTimestamp();
            CSharpScript script = ResourceLoader.Load<CSharpScript>(path) ??
                throw new InvalidOperationException($"Could not prepare gameplay node script '{path}'.");
            _scripts.Add(path, script);
            if (OracleRoomLoadDiagnostics.IsEnabled)
                GD.Print(FormattableString.Invariant(
                    $"SCRIPT_LOAD path={path} ms={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F3}"));
            yield return false;
        }
        foreach (bool step in PrepareNativeConstructors()) yield return step;
    }

    internal IEnumerable<bool> PrepareNativeConstructors()
    {
        // only warm constructors with local defaults. Keep detached nodes out of the tree and object pools
        // so no gameplay callbacks run.
        foreach (var entry in new (Type Type, Func<Node> Create)[]
        {
            (typeof(LynnaShopItem), static () => new LynnaShopItem()),
            (typeof(TimePortal), static () => new TimePortal())
        })
        {
            if (_preparedConstructors.Contains(entry.Type)) continue;
            long started = Stopwatch.GetTimestamp();
            Node presenter = entry.Create();
            presenter.Free();
            _preparedConstructors.Add(entry.Type);
            if (OracleRoomLoadDiagnostics.IsEnabled)
                GD.Print(FormattableString.Invariant(
                    $"SCRIPT_CONSTRUCTOR type={entry.Type.Name} detached=true ms={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F3}"));
            yield return false;
        }
    }

    internal void Clear()
    {
        _scripts.Clear();
        _preparedConstructors.Clear();
    }
}
