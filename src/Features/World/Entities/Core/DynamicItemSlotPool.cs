
namespace Oracles;

// getFreeItemSlot scans $d7-$db. Reserved $d6/$dc-$df never participate.
// A liveness predicate represents itemDelete without waiting for scene cleanup.
internal sealed class DynamicItemSlotPool
{
    private readonly Entry?[] _slots = new Entry[5];
    private Entry? Live(int index)
    {
        Entry? entry=_slots[index];
        if(entry is not null && !entry.IsLive()) _slots[index]=entry=null;
        return entry;
    }
    internal int FindFree()
    {
        for(int i=0;i<_slots.Length;i++) if(Live(i) is null) return i+0xd7;
        return -1;
    }
    internal int FreeCount => _slots.Length - LiveOwners().Count();
    internal int TryAllocate(object owner,int itemId,Func<bool> isLive,int? restoredSlot=null,Func<int>? currentId=null)
    {
        if(itemId is <0 or >255) throw new ArgumentOutOfRangeException(nameof(itemId));
        for(int i=0;i<_slots.Length;i++)
            if(ReferenceEquals(Live(i)?.Owner,owner))
                throw new InvalidOperationException($"ITEM${itemId:x2} already owns slot${i+0xd7:x2}.");
        if (restoredSlot is { } saved && (saved is < 0xd7 or > 0xdb || Live(saved - 0xd7) is not null))
            throw new InvalidOperationException($"ITEM${itemId:x2}: saved slot${saved:x2} cannot be rebound.");
        int slot=restoredSlot ?? FindFree();
        if(slot>=0) _slots[slot-0xd7]=new(owner,itemId,isLive,currentId);
        return slot;
    }
    internal object? FindItem(int itemId,int afterSlot=0xd6)
    {
        for(int i=0;i<_slots.Length;i++)
            if(i+0xd7>afterSlot && Live(i) is Entry entry && entry.ItemId==itemId) return entry.Owner;
        return null;
    }
    internal int SlotOf(object owner)
    {
        for(int i=0;i<_slots.Length;i++) if(ReferenceEquals(Live(i)?.Owner,owner)) return i+0xd7;
        return -1;
    }
    internal void Clear() => Array.Clear(_slots);
    internal object? OwnerAt(int slot) => slot is >= 0xd7 and <= 0xdb ? Live(slot - 0xd7)?.Owner : null;
    // diagnostics must not reclaim a retired slot while observing it.
    internal (object Owner, int Id)? InspectSlot(int page) =>
        page is >= 0xd7 and <= 0xdb && _slots[page - 0xd7] is { } entry && entry.IsLive()
            ? (entry.Owner, entry.ItemId) : null;

    // read each slot when reached, not a snapshot: a later allocation runs
    // now; replacement in an already visited slot waits for the next pass.
    internal IEnumerable<object> LiveOwners()
    {
        for(int i=0;i<_slots.Length;i++)
            if(Live(i) is Entry entry) yield return entry.Owner;
    }
    // Item.id can change in-place (for example ITEM24 Mystery selects
    // its actual seed on contact). The slot and owner do not change.
    private sealed record Entry(object Owner,int InitialItemId,Func<bool> IsLive,Func<int>? CurrentId)
    {
        internal int ItemId => CurrentId?.Invoke() ?? InitialItemId;
    }
}
