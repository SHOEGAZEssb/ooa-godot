namespace Oracle.Core;

public sealed partial class FileSelection
{
    private IPendingSlotErase? _pendingErase;
    private int _eraseUpdates;
    public int EraseDisplayedQuarters { get; private set; }
    public int? ErasedSlot { get; private set; }

    private void OpenErase()
    {
        _pendingErase = null;
        _lower = 0;
        Selection = FileActions;
        _enterNext = FileSelectionScreen.EraseSelect;
    }

    private void TickErase(FrontendInput pressed)
    {
        switch (Screen)
        {
            case FileSelectionScreen.EraseSelect:
                if ((pressed & FrontendInput.Up) != 0)
                    Selection = (Selection + Slots) % (Slots + 1);
                else if ((pressed & FrontendInput.Down) != 0)
                    Selection = (Selection + 1) % (Slots + 1);
                else if (Confirm(pressed))
                    SelectEraseSlot();
                break;
            case FileSelectionScreen.EraseConfirm:
                if ((pressed & FrontendInput.B) != 0)
                    ReturnToEraseList();
                else if ((pressed & FrontendInput.Left) != 0)
                    _lower = 0;
                else if ((pressed & FrontendInput.Right) != 0)
                    _lower = 1;
                else if (Confirm(pressed))
                {
                    if (_lower == 0)
                        EndErase();
                    else
                    {
                        _eraseUpdates = 0;
                        Screen = FileSelectionScreen.EraseDrain;
                    }
                }
                break;
            case FileSelectionScreen.EraseDrain:
                // The original decrements a quarter every other menu update,
                // then erases on the next eligible update after reaching zero.
                if ((++_eraseUpdates & 1) != 0)
                    break;
                if (EraseDisplayedQuarters > 0)
                    EraseDisplayedQuarters--;
                else
                    CommitErase();
                break;
        }
    }

    private void SelectEraseSlot()
    {
        if (Selection == FileActions)
        {
            EndErase();
            return;
        }
        try
        {
            var pending = _saves.PrepareErase(Selection);
            if (pending.Summary?.File != _files[Selection] || pending.Summary?.HeartQuarters !=
                (_files[Selection] is null ? null : _healthCapacity[Selection]))
                throw new InvalidOperationException("The selected file changed before confirmation.");
            _pendingErase = pending;
            EraseDisplayedQuarters = pending.Summary?.HeartQuarters ?? 0;
            _lower = 0;
            Screen = FileSelectionScreen.EraseConfirm;
        }
        catch (Exception error) when (IsReadError(error) || error is InvalidOperationException)
        {
            RejectErase();
        }
    }

    private void CommitErase()
    {
        try
        {
            _pendingErase!.Confirm();
            if (_pendingErase.Summary is not null)
                ErasedSlot = Selection;
            RefreshSlot(Selection);
        }
        catch (Exception error) when (IsReadError(error) || error is InvalidOperationException)
        {
            RejectErase();
            return;
        }
        EndErase();
    }

    private void RejectErase()
    {
        RefreshSlot(Selection);
        UnavailableAction = UnavailableFileAction.EraseSlotChanged;
        ReturnToEraseList();
    }

    private void ReturnToEraseList()
    {
        _pendingErase = null;
        Screen = FileSelectionScreen.EraseSelect;
    }

    private void EndErase()
    {
        _pendingErase = null;
        _enterNext = FileSelectionScreen.Files;
    }
}
