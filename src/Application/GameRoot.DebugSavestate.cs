
namespace Oracles;

public partial class GameRoot
{
    private string _debugSavestateStatus = string.Empty;
    private double _debugSavestateStatusFrames;
    private Func<bool>? _canCaptureDebugState;
    private Func<double>? _debugAnimationTicks;
    private Func<DebugSavestateData, DebugCommandResult>? _restoreDebugState;

    internal virtual SaveResult StoreDebugStateSlot(int slot, DebugSavestateData state) =>
        DebugSavestateStore.SaveSlot(slot,state);
    internal virtual DebugSavestateLoadResult LoadDebugStateSlot(int slot) =>
        DebugSavestateStore.LoadSlot(_selectedGame,slot);

    private bool CanCaptureDebugSavestate() =>
        _gameplaySession is { CanCaptureDebugState: true, Menus.CanUseDebugObjects: true } && _canCaptureDebugState?.Invoke() == true;

    internal DebugSavestateData CaptureDebugSavestate() =>
        _gameplaySession is { Active: true } session && _debugAnimationTicks is not null
            ? session.CaptureDebugState(_debugAnimationTicks()) : throw new InvalidOperationException("No active gameplay session for savestate capture.");

    internal void RestoreDebugSavestate(DebugSavestateData state)
    {
        if (TryRestoreDebugSavestate(state).RejectionReason is { } reason)
            throw new ArgumentException(reason, nameof(state));
    }

    internal DebugCommandResult TryRestoreDebugSavestate(DebugSavestateData state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_gameplaySession is not { Active: true } session || _restoreDebugState is null)
            throw new InvalidOperationException("No active gameplay session for savestate restore.");
        if (state.Game != _selectedGame)
            return DebugCommandResult.Rejected("Cannot load another game's debug savestate.");
        if (!session.Rooms.HasRoom(state.Group,state.Room))
            return DebugCommandResult.Rejected($"Debug state room ${state.Group:x2}:${state.Room:x2} has no imported content.");
        session.ValidateDebugState(state);
        DebugCommandResult result = _restoreDebugState(state);
        if (result.RejectionReason is null)
            (_gameplaySession ?? throw new InvalidOperationException("Debug restore did not compose a gameplay session.")).RestoreDebugPlayerBindings();
        return result;
    }

    internal void UpdateRoomDebugLabel()
    {
        if (_gameplaySession is not { Active: true } session) return;
        string roomText = $"{session.Rooms.ActiveGroup:x1}:{session.Rooms.CurrentRoom.Id:x2}";
        if (_debugCollision.CollisionsDisabled)
            roomText += " NOCLIP";
        if (_debugFastForward)
            roomText += " FF x4";
        if (_debugSavestateStatusFrames > 0.0 &&
            !string.IsNullOrEmpty(_debugSavestateStatus))
        {
            roomText += $"  {_debugSavestateStatus}";
        }
        if (_roomDebug.Text != roomText)
            _roomDebug.Text = roomText;
    }

    private void AdvanceDebugSavestateStatus(double delta)
    {
        if (_debugSavestateStatusFrames <= 0.0)
            return;

        _debugSavestateStatusFrames = Math.Max(
            0.0,
            _debugSavestateStatusFrames - delta * FixedUpdateClock.UpdatesPerSecond);
        if (_debugSavestateStatusFrames == 0.0)
            _debugSavestateStatus = string.Empty;
    }

    private void SetDebugSavestateStatus(string status)
    {
        _debugSavestateStatus = status;
        _debugSavestateStatusFrames = 120.0;
        UpdateRoomDebugLabel();
    }

    internal void ClearDebugSavestateStatus()
    {
        _debugSavestateStatus = string.Empty;
        _debugSavestateStatusFrames = 0.0;
        UpdateRoomDebugLabel();
    }

    private void HandleGameplayDebugInput(InputEvent @event)
    {
        if (_gameplaySession is not { Active: true } ||
            _frontendIntro is not null ||
            _mainMenu is not null ||
            _newGameIntro is not null)
        {
            return;
        }

        if (!DebugSavestateController.TryDecodeInput(@event, out var command))
            return;

        GetViewport().SetInputAsHandled();
        if (command.Kind == DebugSavestateCommandKind.Save)
        {
            if (!CanCaptureDebugSavestate())
            {
                SetDebugSavestateStatus($"S{command.Slot} BUSY");
                return;
            }

            SaveResult result = StoreDebugStateSlot(
                command.Slot,
                CaptureDebugSavestate());
            if (result.Success)
            {
                GD.Print($"Saved debug state slot {command.Slot}.");
                SetDebugSavestateStatus($"S{command.Slot} SAVED");
            }
            else
            {
                GD.PushWarning(
                    $"Could not save debug state slot {command.Slot}: " +
                    result.ErrorMessage);
                SetDebugSavestateStatus($"S{command.Slot} SAVE ERR");
            }
            return;
        }

        DebugSavestateLoadResult loaded =
            LoadDebugStateSlot(command.Slot);
        if (loaded.Success)
        {
            try
            {
                if (TryRestoreDebugSavestate(loaded.State!).RejectionReason is { } reason)
                {
                    GD.Print($"Could not load debug state slot {command.Slot}: {reason}");
                    SetDebugSavestateStatus($"S{command.Slot} LOAD ERR");
                    return;
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
            {
                GD.PushWarning($"Could not load debug state slot {command.Slot}: {exception}");
                SetDebugSavestateStatus($"S{command.Slot} LOAD ERR");
                return;
            }
            GD.Print($"Loaded debug state slot {command.Slot}.");
            SetDebugSavestateStatus($"S{command.Slot} LOADED");
        }
        else if (!loaded.Found)
        {
            SetDebugSavestateStatus($"S{command.Slot} EMPTY");
        }
        else
        {
            GD.PushWarning(
                $"Could not load debug state slot {command.Slot}: " +
                loaded.ErrorMessage);
            SetDebugSavestateStatus($"S{command.Slot} LOAD ERR");
        }
    }




}
