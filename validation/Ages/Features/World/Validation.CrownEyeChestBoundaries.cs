
namespace Oracles;

public partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownEyeChestBoundaries()
    {
        CompareChestAfterPuffGatesRom();
        CompareChestAfterPuffCapacityRom();
        GD.Print("Compared native chest-script exact trigger, one-time item gate, text initialization, command yields, puff slot/lifetime, queue rejection, completion and re-entry.");
    }
}
