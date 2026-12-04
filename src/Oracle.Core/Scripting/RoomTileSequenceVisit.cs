namespace Oracle.Core;

/// <summary>Runs a room's imported tile sequence, including native shake and persistent completion.</summary>
internal sealed class RoomTileSequenceVisit
{
    private readonly RoomScreenShake _shake = new();

    internal TimedTileSequence? Sequence { get; private set; }
    internal (int X, int Y) ShakeOffset => _shake.Offset;

    internal bool TryStart(TimedTileRecipe recipe, RoomTileState tiles)
    {
        if (Sequence is not null || recipe.Stages.Length == 0)
            return false;
        Sequence = new(recipe, tiles);
        return true;
    }

    internal void Tick(OracleRandom random, RoomProgress progress)
    {
        if (Sequence is not { } sequence)
            return;
        var previousStage = sequence.Stage;
        sequence.Tick();
        if (sequence.Stage != previousStage)
        {
            _shake.Start(sequence.Recipe.ShakeUpdates);
            if (sequence.Complete)
                progress.Merge(new(sequence.Recipe.Group, sequence.Recipe.Room), sequence.Recipe.CompletionFlag);
        }
        _shake.Tick(random);
    }

    internal void Enter(TimedTileRecipe? recipe, RoomProgress progress, Func<RoomTileState> tiles)
    {
        Sequence = null;
        _shake.Clear();
        if (recipe is { Stages.Length: > 0 } &&
            (progress.FlagsAt(new(recipe.Group, recipe.Room)) & recipe.CompletionFlag) != 0)
            Sequence = TimedTileSequence.RestoreCompleted(recipe, tiles());
    }

    internal void ClearShake() => _shake.Clear();
}
