
namespace Oracles;

/// <summary>Latches host presses until the first simulation update. Catch-up updates retain only held input.</summary>
internal sealed class ApplicationInputBuffer
{
    private static readonly string[] SampledActions =
    {
        "move_up",
        "move_right",
        "move_down",
        "move_left",
        "attack",
        "item",
        "map",
        "inventory",
        "debug_map_travel",
        "debug_collision",
        "debug_flags",
        "debug_object_spawner"
    };
    private static readonly StringName[] SampledActionNames =
        Array.ConvertAll(SampledActions, static action => new StringName(action));

    private readonly HashSet<string> _pressed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pendingJustPressed =
        new(StringComparer.Ordinal);
    private Vector2 _movement;

    internal void CaptureHostFrame()
    {
        _pressed.Clear();
        for (int index = 0; index < SampledActions.Length; index++)
        {
            string action = SampledActions[index];
            StringName name = SampledActionNames[index];
            // gameplay debug actions may still be unregistered during title and file selection.
            if (!InputMap.HasAction(name))
                continue;
            if (Godot.Input.IsActionPressed(name))
                _pressed.Add(action);
            if (Godot.Input.IsActionJustPressed(name))
                _pendingJustPressed.Add(action);
        }
        _movement = Input.ReadMovement();
    }

    internal ApplicationInputSnapshot ConsumeOriginalUpdate()
    {
        var snapshot = new ApplicationInputSnapshot(
            _pressed,
            _pendingJustPressed,
            _movement);
        _pendingJustPressed.Clear();
        return snapshot;
    }

    internal void CaptureSample(
        IEnumerable<string> pressed,
        IEnumerable<string> justPressed,
        Vector2 movement)
    {
        _pressed.Clear();
        foreach (string action in pressed)
            _pressed.Add(action);
        foreach (string action in justPressed)
            _pendingJustPressed.Add(action);
        _movement = movement;
    }

    internal void Clear()
    {
        _pressed.Clear();
        _pendingJustPressed.Clear();
        _movement = Vector2.Zero;
    }
}

internal readonly struct ApplicationInputSnapshot
{
    private readonly HashSet<string> _pressed;
    private readonly HashSet<string> _justPressed;

    internal Vector2 Movement { get; }

    internal ApplicationInputSnapshot(
        IEnumerable<string> pressed,
        IEnumerable<string> justPressed,
        Vector2 movement)
    {
        _pressed = new HashSet<string>(pressed, StringComparer.Ordinal);
        _justPressed = new HashSet<string>(
            justPressed, StringComparer.Ordinal);
        Movement = movement;
    }

    internal bool IsPressed(string action) => _pressed.Contains(action);
    internal bool IsJustPressed(string action) =>
        _justPressed.Contains(action);
}
