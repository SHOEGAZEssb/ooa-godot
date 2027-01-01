
namespace Oracles;

// getFreeItemSlot scans $d7-$db. Reserved $d6/$dc-$df never participate.
// A liveness predicate represents itemDelete without waiting for scene cleanup.
internal sealed class DynamicItemSlotPool(OracleRuntimeState? memory = null)
{
    internal const int FirstPage = 0xd7, Capacity = 5, LastPage = FirstPage + Capacity - 1;
    private readonly Entry?[] _slots = new Entry[Capacity];
    private Entry? Live(int index)
    {
        Entry? entry=_slots[index];
        if (entry is not null && !entry.IsLive())
        {
            ClearPublishedEnabled(index, entry);
            _slots[index] = entry = null;
        }
        return entry;
    }
    internal int FindFree()
    {
        for(int i=0;i<_slots.Length;i++) if(Live(i) is null) return i+FirstPage;
        return -1;
    }
    internal int FreeCount => _slots.Length - LiveOwners().Count();
    internal int TryAllocate(object owner,int itemId,Func<bool> isLive,int? restoredSlot=null,Func<int>? currentId=null)
    {
        if(itemId is <0 or >255) throw new ArgumentOutOfRangeException(nameof(itemId));
        for(int i=0;i<_slots.Length;i++)
            if(ReferenceEquals(Live(i)?.Owner,owner))
                throw new InvalidOperationException($"ITEM${itemId:x2} already owns slot${i+FirstPage:x2}.");
        if (restoredSlot is { } saved && (saved is < FirstPage or > LastPage || Live(saved - FirstPage) is not null))
            throw new InvalidOperationException($"ITEM${itemId:x2}: saved slot${saved:x2} cannot be rebound.");
        int slot=restoredSlot ?? FindFree();
        if(slot>=0) _slots[slot-FirstPage]=new(owner,itemId,isLive,currentId);
        return slot;
    }
    internal object? FindItem(int itemId,int afterSlot=0xd6)
    {
        for(int i=0;i<_slots.Length;i++)
            if(i+FirstPage>afterSlot && Live(i) is Entry entry && entry.ItemId==itemId) return entry.Owner;
        return null;
    }
    internal int SlotOf(object owner)
    {
        for(int i=0;i<_slots.Length;i++) if(ReferenceEquals(Live(i)?.Owner,owner)) return i+FirstPage;
        return -1;
    }
    // Bind only source-owned enabled registers. A stale presenter cannot
    // write to or delete a successor in the same physical page.
    internal Action<byte, byte> BindNativeEnabled(int page, object owner)
    {
        int index = page - FirstPage;
        if (memory is null || index < 0 || index >= _slots.Length ||
            _slots[index] is not { } entry || !ReferenceEquals(entry.Owner, owner))
            throw new InvalidOperationException("Native ITEM enabled requires its bound physical owner.");
        entry.EnabledPublished = true;
        return (mask, value) =>
        {
            if (!ReferenceEquals(_slots[index], entry)) return;
            int address = page << 8;
            memory.SetWramByte(address, (byte)((memory.ReadWramByte(address) & ~mask) | (value & mask)));
        };
    }

    internal bool NativeEnabledKnown(int page, object owner) =>
        page is >= FirstPage and <= LastPage && _slots[page - FirstPage] is { EnabledPublished: true } entry &&
        ReferenceEquals(entry.Owner, owner);

    private void ClearPublishedEnabled(int index, Entry entry)
    {
        if (entry.EnabledPublished) memory!.SetWramByte((FirstPage + index) << 8, 0);
    }

    internal void Clear()
    {
        for (int index = 0; index < _slots.Length; index++)
            if (_slots[index] is { } entry) ClearPublishedEnabled(index, entry);
        Array.Clear(_slots);
    }
    internal object? OwnerAt(int slot) => slot is >= FirstPage and <= LastPage ? Live(slot - FirstPage)?.Owner : null;
    // diagnostics must not reclaim a retired slot while observing it.
    internal (object Owner, int Id)? InspectSlot(int page) =>
        page is >= FirstPage and <= LastPage && _slots[page - FirstPage] is { } entry && entry.IsLive()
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
        internal bool EnabledPublished { get; set; }
        internal int ItemId => CurrentId?.Invoke() ?? InitialItemId;
    }
}
