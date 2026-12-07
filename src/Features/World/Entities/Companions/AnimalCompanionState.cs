namespace Oracles;

// Shared entries in the ricky.s, dimitri.s and moosh.s special-object dispatch tables.
// The remaining entries belong to each animal's own handler.
internal static class AnimalCompanionState
{
    internal const byte Initializing = 0x00;
    internal const byte WaitingForMount = 0x01;
    internal const byte Mounting = 0x03;
    internal const byte FallingIntoHazard = 0x04;
    internal const byte Riding = 0x05;
    internal const byte Dismounted = 0x06;
    internal const byte JumpingDownCliff = 0x07;
    internal const byte Inactive = 0x09;
    internal const byte Scripted = 0x0a;
    internal const byte FluteEntrance = 0x0c;
}
