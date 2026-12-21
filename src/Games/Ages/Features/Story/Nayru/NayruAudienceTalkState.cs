
namespace Oracles;
internal sealed class NayruAudienceTalkState(string actor, int resetAnimation, int resetDelay)
{
    public string Actor { get; } = actor;
    public int ResetAnimation { get; } = resetAnimation;
    public int ResetDelay { get; } = resetDelay;
    public bool WaitingForText { get; set; } = true;
    public int Counter { get; set; }

}
