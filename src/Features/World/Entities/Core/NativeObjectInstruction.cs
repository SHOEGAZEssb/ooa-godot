namespace Oracles;

internal sealed record NativeObjectInstruction(int Address, int Next, int Opcode, bool Header,
    int Flags, int Id, int SubId, int Y, int X, int Position, int Var03, int Target, int Mask, string Source)
{
    // objectCreateInteraction starts a fresh slot, not a copy of the
    // parent's placement variables. Only id, subid and position are written.
    internal NativeObjectInstruction FreshInteraction(int id, int subid, int y, int x) =>
        new(Address, Next, 2, false, 0, id, subid, y & 0xff, x & 0xff, 0, 0, 0, 0, Source);

    internal bool IsInteraction => Opcode is 1 or 2 || Opcode == 9 && Flags == 0;
}
