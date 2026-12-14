namespace Oracles;

// linkedGameNpcScript selects the text before showloadedtext. The script in
// each game still owns the branches, wait counters and input transitions.
internal readonly record struct LinkedSecretDialogue(
    int BeganFlag, int ShortSecretIndex,
    LinkedSecretText Offer, LinkedSecretText Refusal, LinkedSecretText Explanation,
    LinkedSecretText Secret, LinkedSecretText Final, LinkedSecretText? RepeatExplanation = null)
{
    internal LinkedSecretText Select(string handler) => handler switch
    {
        "linkedNpc_selectOffer" => Offer,
        "linkedNpc_selectRefusal" => Refusal,
        "linkedNpc_selectExplanation" => Explanation,
        "linkedNpc_selectSecret" => Secret,
        "linkedNpc_selectFinal" => Final,
        "linkedNpc_selectRepeatExplanation" when RepeatExplanation is { } repeat => repeat,
        _ => throw new InvalidOperationException($"Unknown linkedGameNpcScript text selector '{handler}'.")
    };

    internal static string InsertSecret(string message, string secret) =>
        message.Replace("\\secret1", secret, StringComparison.OrdinalIgnoreCase);
}

internal readonly record struct LinkedSecretText(int Id, string Message);
