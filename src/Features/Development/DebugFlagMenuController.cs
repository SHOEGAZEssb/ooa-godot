
namespace Oracles;

/// <summary>Owns the debug editor's pause lease and input while it edits live game state.</summary>
public sealed class DebugFlagMenuController : IDisposable
{
    private const string InputAction = "debug_flags";
    private readonly DebugFlagScreen _screen;
    private readonly RoomSession _rooms;
    private readonly GameplayPauseController _pause;
    private readonly Func<bool> _canOpen;
    private readonly InventoryState _inventory;
    private readonly Action _companionChanged;
    private int _companionOnOpen;
    private PauseLease? _pauseLease;

    public bool IsActive { get; private set; }

    public DebugFlagMenuController(
        DebugFlagScreen screen,
        RoomSession rooms,
        GameplayPauseController pause,
        Func<bool> canOpen,
        InventoryState inventory,
        Action companionChanged)
    {
        _screen = screen;
        _rooms = rooms;
        _pause = pause;
        _canOpen = canOpen;
        _inventory = inventory;
        _companionChanged = companionChanged;
        EnsureInputAction();
    }

    public void Update()
    {
        if (Input.IsActionJustPressed(InputAction))
        {
            if (IsActive)
                Close();
            else if (_canOpen())
                Open();
            return;
        }

        if (!IsActive)
            return;
        if (Input.IsActionJustPressed("attack"))
            _screen.ActivateSelection();
        else if (Input.IsActionJustPressed("move_up"))
            _screen.MoveVertical(-1);
        else if (Input.IsActionJustPressed("move_down"))
            _screen.MoveVertical(1);
        else if (Input.IsActionJustPressed("move_left"))
            _screen.MoveHorizontal(-1);
        else if (Input.IsActionJustPressed("move_right"))
            _screen.MoveHorizontal(1);
    }

    internal void OpenImmediatelyForValidation() => Open();
    internal void CloseImmediatelyForValidation() => Close();

    private void Open()
    {
        _pauseLease = _pause.TryAcquire(this);
        if (_pauseLease is null)
            return;
        _companionOnOpen = _inventory.AnimalCompanion;
        _screen.Open(_rooms.ActiveGroup, _rooms.CurrentRoom.Id);
        IsActive = true;
    }

    private void Close()
    {
        _screen.Close();
        IsActive = false;
        _pauseLease?.Dispose();
        _pauseLease = null;
        if (_inventory.AnimalCompanion != _companionOnOpen)
            _companionChanged();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (IsActive) _screen.Close();
        IsActive = false;
        _pauseLease?.Dispose();
        _pauseLease = null;
    }

    private static void EnsureInputAction()
    {
        if (InputMap.HasAction(InputAction))
            return;
        InputMap.AddAction(InputAction);
        InputMap.ActionAddEvent(InputAction, new InputEventKey { PhysicalKeycode = Key.F1 });
    }
}
