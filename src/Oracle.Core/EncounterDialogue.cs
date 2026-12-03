namespace Oracle.Core;

/// <summary>Source-derived dialogue beats triggered by the active enemy count.</summary>
public readonly record struct EncounterDialogueRecipe(ushort LastEnemyText, byte LastEnemyDelay,
    ushort ClearedText, byte ClearedDelayAfterLastEnemyText);

/// <summary>Runs the optional last-enemy warning and the encounter-clear line.</summary>
public sealed class EncounterDialogue(EncounterDialogueRecipe recipe)
{
    private enum Beat { Watching, WaitingToWarn, Warning, WaitingForClear, WaitingToFinish, Finish, Complete }
    private Beat _beat;
    private int _remaining;

    public ushort? Text { get; private set; }
    public bool Complete => _beat == Beat.Complete;
    public bool IsVictoryLine => _beat == Beat.Finish;

    public void Tick(int enemies)
    {
        switch (_beat)
        {
            case Beat.Watching when enemies == 0:
                // The native branch yields before executing its target.
                (_remaining, _beat) = (1, Beat.WaitingToFinish);
                break;
            case Beat.Watching when enemies == 1:
                (_remaining, _beat) = (recipe.LastEnemyDelay + 1, Beat.WaitingToWarn);
                break;
            case Beat.WaitingToWarn when --_remaining == 0:
                Show(recipe.LastEnemyText, Beat.Warning);
                break;
            case Beat.WaitingForClear when enemies == 0:
                (_remaining, _beat) = (recipe.ClearedDelayAfterLastEnemyText + 1, Beat.WaitingToFinish);
                break;
            case Beat.WaitingToFinish when --_remaining == 0:
                Show(recipe.ClearedText, Beat.Finish);
                break;
        }
    }

    public void CloseText()
    {
        if (Text is null)
            return;
        Text = null;
        _beat = _beat == Beat.Warning ? Beat.WaitingForClear : Beat.Complete;
    }

    private void Show(ushort text, Beat at)
        => (Text, _beat) = (text, at);
}
