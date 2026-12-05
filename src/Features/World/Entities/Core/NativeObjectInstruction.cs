namespace Oracles;

internal sealed record NativeObjectInstruction(int Address, int Next, int Opcode, bool Header,
    int Flags, int Id, int SubId, int Y, int X, int Position, int Var03, int Target, int Mask, string Source)
{
    internal bool IsInteraction => Opcode is 1 or 2 || Opcode == 9 && Flags == 0;
}
