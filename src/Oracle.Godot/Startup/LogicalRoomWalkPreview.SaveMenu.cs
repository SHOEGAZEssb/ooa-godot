using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private GameplaySession? _session;
    private readonly Dictionary<int, Texture2D> _saveScreens = [];
    private SaveMenu? _saveMenu;
    private Action? _returnFromSave;
    private string? _saveError;

    internal void BindSession(GameplaySession session)
    {
        if (_session is not null)
            throw new InvalidOperationException("This view already belongs to a gameplay session.");
        session.BindRoom(_walk);
        _session = session;
    }

    public override void _ExitTree()
    {
        _session?.Retire();
        _gameplayAudio = null;
    }

    internal void EnableSaveMenu(SaveMenuArt art, Action returnToTitle)
    {
        if (_session is null)
            throw new InvalidOperationException("The save menu needs a bound gameplay session.");
        _returnFromSave = returnToTitle;
        for (var index = 0; index < 4; index++)
        {
            var pixels = new byte[StartupClip.Width * StartupClip.Height * 3];
            art.CopyRgb(index == 0 ? null : (SaveMenuChoice)(index - 1), pixels);
            using var image = Image.CreateFromData(StartupClip.Width, StartupClip.Height, false, Image.Format.Rgb8, pixels);
            _saveScreens.Add(index, ImageTexture.CreateFromImage(image));
        }
    }

    private bool TickSaveMenu()
    {
        if (_session is not { } session || _returnFromSave is null)
            return false;
        if (_saveMenu is null)
        {
            if (!Input.IsActionJustPressed(EquipmentAction) || !Input.IsActionJustPressed(MapAction))
                return false;
            if (!_walk.CanSaveProgress || _activeItemText is not null || _equipmentMenu?.IsOpen == true ||
                _map is not null || _overworldMap is not null)
                return false;
            _saveMenu = new SaveMenu();
            _saveError = null;
            GD.Print($"ORACLE_SAVE_MENU_OPEN {_game} slot={session.Slot + 1}");
        }
        else
        {
            var buttons = FrontendInput.None;
            if (Input.IsActionPressed(ItemA)) buttons |= FrontendInput.A;
            if (Input.IsActionPressed(ItemB)) buttons |= FrontendInput.B;
            if (Input.IsActionPressed(EquipmentAction)) buttons |= FrontendInput.Start;
            if (Input.IsActionPressed(MapAction)) buttons |= FrontendInput.Select;
            if (Input.IsActionPressed("ui_up")) buttons |= FrontendInput.Up;
            if (Input.IsActionPressed("ui_down")) buttons |= FrontendInput.Down;
            _saveMenu.Tick(buttons);
            if (_saveMenu.PendingSave is not null)
            {
                try
                {
                    session.Save();
                    _saveError = null;
                    GD.Print($"ORACLE_GAME_SAVED {_game} slot={session.Slot + 1}");
                }
                catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
                {
                    _saveMenu.RejectSave();
                    _saveError = "Could not save. B to return.";
                    GD.PushWarning(error.Message);
                }
            }
            if (_saveMenu.Outcome is { } outcome)
            {
                _saveMenu = null;
                if (outcome == SaveMenuChoice.SaveAndQuit && _returnFromSave is { } done)
                {
                    SetPhysicsProcess(false);
                    Callable.From(done).CallDeferred();
                }
            }
        }
        QueueRedraw();
        return true;
    }

    private bool DrawSaveMenu()
    {
        if (_saveMenu is not { } menu)
            return false;
        var index = menu.CursorVisible ? 1 + (int)menu.Cursor : 0;
        DrawTexture(_saveScreens[index], new Vector2(0, -ProloguePresentation.HudHeight));
        if (_saveError is { } error)
        {
            DrawRect(new Rect2(6, 105, 148, 18), Colors.Black);
            DrawString(ThemeDB.FallbackFont, new Vector2(10, 118), error, fontSize: 9);
        }
        return true;
    }
}
