namespace Oracles;

// bank0.s:getFreePartSlot/getFreeInteractionSlot scan enabled bytes in physical order.
// Deleted actors may outlive their slot; releasing one must not remove its successor.
internal abstract class ObjectSlotPool(string sourcePool, int firstDynamicSlot)
{
    internal const int Capacity = 16;
    private readonly IRoomEntity?[] _slots = new IRoomEntity?[Capacity];

    internal IRoomEntity? At(int index) => index is >= 0 and < Capacity ? _slots[index] : null;
    internal IRoomEntity? Resolve(int index) => At(index) is { } entity &&
        entity is not IRoomEntityLifetime { Finished: true } ? entity : null;

    internal int IndexOf(IRoomEntity entity)
    {
        for (int index = 0; index < Capacity; index++)
            if (ReferenceEquals(_slots[index],entity)) return index;
        return -1;
    }

    internal int RequireIndex(IRoomEntity entity) => IndexOf(entity) is var index && index >= 0 ? index :
        throw new InvalidOperationException($"{sourcePool}: {entity.GetType().Name} has no bound native slot.");

    internal int FindFree()
    {
        for (int index = firstDynamicSlot; index < Capacity; index++)
            if (Resolve(index) is null) return index;
        return -1;
    }

    internal virtual void Bind(IRoomEntity entity, int index)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (index is < 0 or >= Capacity || Resolve(index) is not null)
            throw new InvalidOperationException($"{sourcePool}: duplicate or invalid native slot ${index:x2}.");
        if (IndexOf(entity) >= 0)
            throw new InvalidOperationException($"{sourcePool}: {entity.GetType().Name} already owns a native slot.");
        _slots[index] = entity;
    }

    internal virtual int Release(IRoomEntity entity)
    {
        int index = IndexOf(entity);
        if (index >= 0) _slots[index] = null;
        return index;
    }

    internal void Swap(IRoomEntity first, IRoomEntity second)
    {
        int firstIndex = IndexOf(first), secondIndex = IndexOf(second);
        if (firstIndex < 0 || secondIndex < 0)
            throw new InvalidOperationException($"{sourcePool}: a native role swap requires both original slots.");
        (_slots[firstIndex],_slots[secondIndex]) = (_slots[secondIndex],_slots[firstIndex]);
    }

    internal IEnumerable<ObjectSlot> OccupiedSlots()
    {
        for (int index = 0; index < Capacity; index++)
            if (_slots[index] is { } entity) yield return new(entity,index);
    }

    internal virtual void Clear() => Array.Clear(_slots);
}

internal readonly record struct ObjectSlot(IRoomEntity Entity, int Index);
