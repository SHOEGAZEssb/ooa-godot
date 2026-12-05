
namespace Oracles;

internal static class DialogueValidationExtensions
{
    internal static void SubmitChoiceForValidation(this DialogueBox dialogue, int choice)
    {
        dialogue.SubmitChoice(choice);
        dialogue.Close();
    }

    // ActionRelease does not clear Godot's just-pressed edge until the next
    // host frame. Synchronous scenarios must supply their own neutral sample.
    internal static bool AdvanceNeutralCharacterClockForValidation(this DialogueBox dialogue, double delta)
    {
        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(
            pressed: [], justPressed: [], movement: Vector2.Zero));
        try
        {
            return dialogue.AdvanceCharacterClockForValidation(delta);
        }
        finally
        {
            Input.EndOriginalUpdate();
        }
    }
}
