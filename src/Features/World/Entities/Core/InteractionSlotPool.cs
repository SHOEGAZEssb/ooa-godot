namespace Oracles;

internal sealed class InteractionSlotPool() : ObjectSlotPool("INTERACTION", firstDynamicSlot:2)
{
    // interactionDelete clears $47, but a subsequent ENEMY alias write can
    // repopulate the inactive byte before getFreeInteractionSlot reuses it.
    // getFreeInteractionSlot only sets enabled; inactive counter2 alias writes survive allocation.
    private readonly byte[] _inactiveCounter2 = new byte[Capacity];
    internal byte ReadRetainedCounter2(int index) => _inactiveCounter2[index];
    internal void WriteRetainedCounter2(int index, byte value) => _inactiveCounter2[index] = value;

    internal override void Clear()
    {
        base.Clear();
        Array.Clear(_inactiveCounter2);
    }
}
