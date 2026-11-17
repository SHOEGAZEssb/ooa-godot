namespace Oracles;

internal sealed class PartSlotPool() : ObjectSlotPool("PART", firstDynamicSlot:0)
{
    internal bool CanAllocate(int count)
    {
        if (Enumerable.Range(0,Capacity).Count(index => Resolve(index) is null) >= count) return true;
        // checkBPartSlotsAvailable increments H past $df when capacity is
        // insufficient and the last page is free; this is an explicit source limit.
        if (Resolve(15) is null)
            throw new NotSupportedException("bank0.s:checkBPartSlotsAvailable would scan beyond the PART pool at $e0c0; this overflowing source capacity check is not represented.");
        return false;
    }
}
