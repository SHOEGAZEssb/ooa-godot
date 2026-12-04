namespace Oracle.Core;

public sealed partial class FileSelection
{
    private IPendingSlotWrite? _pendingCopy;
    public int? CopySourceSlot { get; private set; }
    public (int Source, int Destination)? CopiedSlots { get; private set; }

    private void OpenCopy()
    {
        CopySourceSlot = null;
        _pendingCopy = null;
        _lower = 0;
        Selection = FileActions;
        _enterNext = FileSelectionScreen.CopySource;
    }

    private void TickCopy(FrontendInput pressed)
    {
        if (Screen == FileSelectionScreen.CopyConfirm)
        {
            if ((pressed & FrontendInput.B) != 0)
            {
                _pendingCopy = null;
                Screen = FileSelectionScreen.CopyTarget;
            }
            else if ((pressed & FrontendInput.Left) != 0)
                _lower = 0;
            else if ((pressed & FrontendInput.Right) != 0)
                _lower = 1;
            else if (Confirm(pressed))
                ConfirmCopy();
            return;
        }

        if (Screen == FileSelectionScreen.CopyTarget && (pressed & FrontendInput.B) != 0)
        {
            ReturnToSource();
            return;
        }
        var step = (pressed & FrontendInput.Up) != 0 ? -1 : (pressed & FrontendInput.Down) != 0 ? 1 : 0;
        if (step != 0)
        {
            MoveCopyCursor(step);
            return;
        }
        if (!Confirm(pressed))
            return;

        if (Screen == FileSelectionScreen.CopySource)
        {
            if (Selection == FileActions)
                EndCopy();
            else if (_files[Selection] is null)
                UnavailableAction = _unreadable[Selection] ? UnavailableFileAction.UnreadableSlot : UnavailableFileAction.EmptyCopySource;
            else
            {
                CopySourceSlot = Selection;
                Screen = FileSelectionScreen.CopyTarget;
                // The original target cursor starts at slot 1, unless that is the source.
                Selection = CopySourceSlot == 0 ? 1 : 0;
            }
            return;
        }
        if (Selection == FileActions)
        {
            ReturnToSource();
            return;
        }
        try
        {
            var source = CopySourceSlot!.Value;
            var candidate = _saves.PrepareCopy(source, Selection);
            if (candidate.File != _files[source] || candidate.TargetFile != _files[Selection])
                throw new InvalidOperationException("The selected files changed before confirmation.");
            _pendingCopy = candidate;
            _lower = 0;
            Screen = FileSelectionScreen.CopyConfirm;
        }
        catch (Exception error) when (IsReadError(error) || error is InvalidOperationException)
        {
            RejectCopy();
        }
    }

    private void RejectCopy()
    {
        var from = CopySourceSlot!.Value;
        RefreshSlot(from);
        RefreshSlot(Selection);
        UnavailableAction = UnavailableFileAction.CopySlotChanged;
        _pendingCopy = null;
        if (_files[from] is null)
            ReturnToSource();
        else
            Screen = FileSelectionScreen.CopyTarget;
    }

    private void MoveCopyCursor(int step)
    {
        do
            Selection = (Selection + step + Slots + 1) % (Slots + 1);
        while (Screen == FileSelectionScreen.CopyTarget && Selection == CopySourceSlot);
    }

    private void ReturnToSource()
    {
        Selection = CopySourceSlot!.Value;
        CopySourceSlot = null;
        Screen = FileSelectionScreen.CopySource;
    }

    private void ConfirmCopy()
    {
        if (_lower != 0 && _pendingCopy is { } copy)
        {
            try
            {
                copy.Confirm();
                _files[Selection] = copy.File;
                CopiedSlots = (CopySourceSlot!.Value, Selection);
            }
            catch (Exception error) when (IsReadError(error) || error is InvalidOperationException)
            {
                RejectCopy();
                return;
            }
        }
        EndCopy();
    }

    private void EndCopy()
    {
        CopySourceSlot = null;
        _pendingCopy = null;
        _enterNext = FileSelectionScreen.Files;
    }
}
