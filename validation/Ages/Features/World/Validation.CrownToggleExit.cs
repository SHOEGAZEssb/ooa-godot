namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownToggleExit()
    {
        CompareToggleFloorExitRom();
        ReinitializeGameplayForValidation();
    }
}
