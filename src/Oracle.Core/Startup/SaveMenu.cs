namespace Oracle.Core;

public enum SaveMenuChoice : byte { Continue, SaveAndContinue, SaveAndQuit }
public enum SaveMenuPhase : byte { Opening, Selecting, Confirmed, Closed }

/// <summary>Original normal in-game save prompt; storage remains the host's responsibility.</summary>
public sealed class SaveMenu
{
    // Measured between the simultaneous Start+Select update and the first
    // interactive native menu update. The original holds the chosen row for 30 more.
    public const int OpeningUpdates = 29;
    public const int ConfirmUpdates = 30;

    private FrontendInput _previous = FrontendInput.Start | FrontendInput.Select;
    private int _updates;

    public SaveMenuPhase Phase { get; private set; }
    public SaveMenuChoice Cursor { get; private set; }
    public SaveMenuChoice? PendingSave { get; private set; }
    public SaveMenuChoice? Outcome { get; private set; }
    public bool CursorVisible => Phase is SaveMenuPhase.Opening or SaveMenuPhase.Selecting ||
        Phase == SaveMenuPhase.Confirmed && ((ConfirmUpdates - _updates) & 4) == 0;

    public void Tick(FrontendInput buttons)
    {
        PendingSave = null;
        var pressed = buttons & ~_previous;
        _previous = buttons;
        switch (Phase)
        {
            case SaveMenuPhase.Opening:
                if (++_updates == OpeningUpdates)
                {
                    _updates = 0;
                    Phase = SaveMenuPhase.Selecting;
                }
                break;
            case SaveMenuPhase.Selecting:
                if ((pressed & FrontendInput.Up) != 0)
                    Cursor = (SaveMenuChoice)Math.Max(0, (int)Cursor - 1);
                else if ((pressed & FrontendInput.Down) != 0)
                    Cursor = (SaveMenuChoice)Math.Min((int)SaveMenuChoice.SaveAndQuit, (int)Cursor + 1);
                else if ((pressed & FrontendInput.B) != 0)
                    Close(SaveMenuChoice.Continue);
                else if ((pressed & (FrontendInput.Start | FrontendInput.A)) != 0)
                {
                    if (Cursor != SaveMenuChoice.Continue)
                        PendingSave = Cursor;
                    Phase = SaveMenuPhase.Confirmed;
                }
                break;
            case SaveMenuPhase.Confirmed:
                if (++_updates == ConfirmUpdates)
                    Close(Cursor);
                break;
        }
    }

    public void RejectSave()
    {
        if (PendingSave is null || Phase != SaveMenuPhase.Confirmed)
            throw new InvalidOperationException("No save is pending.");
        PendingSave = null;
        _updates = 0;
        Phase = SaveMenuPhase.Selecting;
    }

    private void Close(SaveMenuChoice choice)
    {
        Outcome = choice;
        Phase = SaveMenuPhase.Closed;
    }
}
