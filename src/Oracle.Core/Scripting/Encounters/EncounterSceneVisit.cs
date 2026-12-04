namespace Oracle.Core;

/// <summary>Runs the imported conversation, aftermath, and departure programs of a room encounter.</summary>
internal sealed class EncounterSceneVisit
{
    private ushort? _victoryText;
    internal SceneScript? Dialogue { get; private set; }
    internal SceneScript? Aftermath { get; private set; }
    internal SceneScript? Departure { get; private set; }
    internal ushort? Text => Dialogue?.Text ?? Aftermath?.Text ?? Departure?.Text;
    internal bool IsVictoryLine => Dialogue?.Text is { } line && line == _victoryText;
    internal bool DepartureLocksTransitions => Departure is { Complete: false };

    internal void Start(EncounterDialogueRecipe? dialogue, SceneProgram? aftermath, SceneProgram? departure,
        Action<SceneEffect, byte>? applyEffect = null, Func<byte, bool>? walk = null,
        Action<RoomSceneEffect, ushort>? applyRoomEffect = null)
    {
        Dialogue = dialogue is null ? null : new SceneScript(dialogue.Program);
        _victoryText = dialogue?.ClearedText;
        Aftermath = aftermath is null ? null : new SceneScript(aftermath, applyEffect, walk, applyRoomEffect);
        Departure = aftermath is not null && departure is not null ? new SceneScript(departure) : null;
    }

    // These are separate update slots. Actor placement and tile publication
    // can happen between battle dialogue and the closing programs.
    internal void TickDialogue(WalkingPosition position, int enemyCount)
        => Dialogue?.Tick(SceneSignal.None, position, enemyCount);

    internal void TickAftermath(WalkingPosition position, byte roomFlags)
        => Aftermath?.Tick(Dialogue?.Complete == true ? SceneSignal.EncounterFinished : SceneSignal.None,
            position, roomFlags: roomFlags);

    internal void TickDeparture(WalkingPosition position)
        => Departure?.Tick(Aftermath?.Complete == true ? SceneSignal.EncounterFinished : SceneSignal.None, position);

    internal void CloseText()
    {
        if (Dialogue?.Text is not null)
            Dialogue.CloseText();
        else if (Aftermath?.Text is not null)
            Aftermath.CloseText();
        else if (Departure?.Text is not null)
            Departure.CloseText();
    }

    internal void Clear() => Start(null, null, null);
}
