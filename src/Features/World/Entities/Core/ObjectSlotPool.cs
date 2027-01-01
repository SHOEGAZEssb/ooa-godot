namespace Oracles;

// bank0.s:getFreePartSlot/getFreeInteractionSlot scan enabled bytes in physical order.
// Deleted actors may outlive their slot; releasing one must not remove its successor.
internal abstract class ObjectSlotPool(string sourcePool, int firstDynamicSlot)
{
    internal const int Capacity = NativeSlotRegistry.Capacity;
    private readonly NativeSlotRegistry _owners = new();

    internal IRoomEntity? At(int index) => _owners.At(index);
    internal IRoomEntity? Resolve(int index) => _owners.Resolve(index);
    internal int IndexOf(IRoomEntity entity) => _owners.IndexOf(entity);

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
        _owners.Set(index, entity);
    }

    internal virtual int Release(IRoomEntity entity)
    {
        int index = IndexOf(entity);
        if (index >= 0) _owners.Set(index, null);
        return index;
    }

    internal void Swap(IRoomEntity first, IRoomEntity second)
    {
        int firstIndex = IndexOf(first), secondIndex = IndexOf(second);
        if (firstIndex < 0 || secondIndex < 0)
            throw new InvalidOperationException($"{sourcePool}: a native role swap requires both original slots.");
        _owners.Swap(firstIndex, secondIndex);
    }

    internal IEnumerable<ObjectSlot> OccupiedSlots() => _owners.OccupiedSlots();

    internal virtual void Clear() => _owners.Clear();
}

internal readonly record struct ObjectSlot(IRoomEntity Entity, int Index);


// physical actor association only. Each pool still decides what constitutes
// a free address, when allocation is reserved, and what bytes survive release.
internal sealed class NativeSlotRegistry
{
    internal const int Capacity = 16;
    private readonly IRoomEntity?[] _owners = new IRoomEntity?[Capacity];

    internal IRoomEntity? At(int index) => index is >= 0 and < Capacity ? _owners[index] : null;
    internal IRoomEntity? Resolve(int index) => At(index) is { } entity &&
        entity is not IRoomEntityLifetime { Finished: true } ? entity : null;
    internal int IndexOf(IRoomEntity entity)
    {
        for (int index = 0; index < Capacity; index++)
            if (ReferenceEquals(_owners[index], entity)) return index;
        return -1;
    }

    internal void Set(int index, IRoomEntity? entity) => _owners[index] = entity;
    internal void Swap(int first, int second) => (_owners[first], _owners[second]) = (_owners[second], _owners[first]);

    internal IEnumerable<ObjectSlot> OccupiedSlots()
    {
        // read each physical address when reached, not a creation-order snapshot.
        for (int index = 0; index < Capacity; index++)
            if (_owners[index] is { } entity) yield return new(entity, index);
    }

    internal void Clear() => Array.Clear(_owners);
}
