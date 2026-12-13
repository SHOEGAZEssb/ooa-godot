namespace Oracles;

/// <summary>
/// While wTextIsActive is set, expose only enabled-bit-7 actors or work outside ordinary object dispatch.
/// </summary>
internal interface IUpdatesDuringDialogueRoomEvent
{
    void UpdateDuringDialogueFrame();
}
