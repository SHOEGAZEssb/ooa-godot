namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownKeyLocks() => CompareDungeonKeyLocksRom(crown:true);
}
