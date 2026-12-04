using Oracle.Core;

internal static class EncounterSceneVisitChecks
{
    internal static void Verify()
    {
        const ushort victory = 0x101;
        var dialogue = new EncounterDialogueRecipe(0x100, victory, new SceneProgram(
            new(SceneOp.AwaitEnemyCount, Value: 0), new(SceneOp.ShowText, Value: victory), new(SceneOp.End)));
        var aftermath = new SceneProgram(
            new(SceneOp.AwaitSignal, Signal: SceneSignal.EncounterFinished), new(SceneOp.AwaitRoomFlags, Value: 0x80),
            new(SceneOp.ShowText, Value: 0x102), new(SceneOp.End));
        var departure = new SceneProgram(
            new(SceneOp.AwaitSignal, Signal: SceneSignal.EncounterFinished), new(SceneOp.ShowText, Value: 0x103), new(SceneOp.End));
        var visit = new EncounterSceneVisit();
        var other = new EncounterSceneVisit();
        visit.Start(dialogue, aftermath, departure);
        other.Start(dialogue, aftermath, departure);
        visit.TickDialogue(default, 1);
        visit.TickAftermath(default, 0x80);
        visit.TickDeparture(default);
        Require(visit.Text is null && visit.DepartureLocksTransitions, "Closing programs advanced before the encounter cleared.");
        visit.TickDialogue(default, 0);
        visit.TickDialogue(default, 0);
        visit.TickAftermath(default, 0x80);
        Require(visit.Text == victory && visit.IsVictoryLine && other.Text is null, "Victory text or visit isolation changed.");
        visit.CloseText();
        visit.TickDialogue(default, 0);
        visit.TickAftermath(default, 0);
        visit.TickAftermath(default, 0);
        Require(visit.Text is null, "The aftermath missed the persistent room flag guard.");
        visit.TickAftermath(default, 0x80);
        visit.TickAftermath(default, 0x80);
        visit.TickDeparture(default);
        Require(visit.Text == 0x102 && !visit.IsVictoryLine, "The departure did not wait for the aftermath textbox.");
        visit.CloseText();
        visit.TickAftermath(default, 0x80);
        visit.TickDeparture(default);
        visit.TickDeparture(default);
        Require(visit.Text == 0x103 && visit.DepartureLocksTransitions, "The departure unlocked before its text closed.");
        visit.CloseText();
        visit.TickDeparture(default);
        Require(visit.Text is null && !visit.DepartureLocksTransitions, "Completing departure did not unlock room transitions.");
        visit.Clear();
        Require(visit.Dialogue is null && visit.Aftermath is null && visit.Departure is null, "The next room inherited an encounter.");
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
