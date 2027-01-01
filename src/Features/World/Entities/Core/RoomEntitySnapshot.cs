using System.Buffers;

namespace Oracles;

// a scoped membership snapshot. Each nested scan owns its own rented array,
// so callbacks may mutate the live list or enter another collision scan.
internal readonly ref struct RoomEntitySnapshot
{
    private readonly IRoomEntity[] _entities;
    private readonly int _count;

    internal RoomEntitySnapshot(List<IRoomEntity> source)
    {
        _count = source.Count;
        _entities = _count == 0 ? Array.Empty<IRoomEntity>() : ArrayPool<IRoomEntity>.Shared.Rent(_count);
        source.CopyTo(_entities);
    }

    // Collision order is a stable partition into five ITEM pages followed
    // by scene order. Sample SlotOf once per original member, as OrderBy
    // did: its liveness checks can retire an old native allocation.
    internal RoomEntitySnapshot(List<IRoomEntity> source, DynamicItemSlotPool items) : this(source)
    {
        try
        {
            Span<int> pageCounts = stackalloc int[DynamicItemSlotPool.Capacity];
            pageCounts.Clear();
            for (int index = 0; index < _count; index++)
            {
                IRoomEntity entity = _entities[index];
                int page = items.SlotOf(entity);
                if (page < 0) continue;
                int bucket = page - DynamicItemSlotPool.FirstPage;
                int insertion = 0;
                for (int lower = 0; lower <= bucket; lower++) insertion += pageCounts[lower];
                pageCounts[bucket]++;
                _entities.AsSpan(insertion, index - insertion).CopyTo(_entities.AsSpan(insertion + 1));
                _entities[insertion] = entity;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // Native post-object order is phase, ENEMY/PART slot, then original scene order.
    // IndexOf is reference-only, so one lookup per pool is equivalent to both LINQ keys.
    private const int PhaseStride = EnemySlotPool.Capacity + 1;
    private static int PostObjectKey(IRoomEntity entity, EnemySlotPool enemies, PartSlotPool parts,
        InteractionSlotPool interactions)
    {
        int slot = enemies.IndexOf(entity);
        if (slot >= 0) return slot;
        slot = parts.IndexOf(entity);
        if (slot >= 0) return PhaseStride + slot;
        int phase = interactions.IndexOf(entity) >= 0 ? 2 : entity.NativePool switch
        {
            NativeObjectPool.Enemy => 0,
            NativeObjectPool.Part => 1,
            _ => 2
        };
        return phase * PhaseStride + EnemySlotPool.Capacity;
    }

    internal static int NativePhase(IRoomEntity entity, EnemySlotPool enemies, PartSlotPool parts,
        InteractionSlotPool interactions) => PostObjectKey(entity, enemies, parts, interactions) / PhaseStride;

    internal RoomEntitySnapshot(List<IRoomEntity> source, EnemySlotPool enemies, PartSlotPool parts,
        InteractionSlotPool interactions) : this(source)
    {
        int[]? rented = null;
        try
        {
            Span<int> keys = _count <= 128 ? stackalloc int[_count] : (rented = ArrayPool<int>.Shared.Rent(_count));
            // Stable insertion: equal keys never move past one another. Each original member is sampled once.
            for (int index = 0; index < _count; index++)
            {
                IRoomEntity entity = _entities[index];
                int key = PostObjectKey(entity, enemies, parts, interactions);
                int insertion = index;
                while (insertion > 0 && keys[insertion - 1] > key) insertion--;
                _entities.AsSpan(insertion, index - insertion).CopyTo(_entities.AsSpan(insertion + 1));
                keys.Slice(insertion, index - insertion).CopyTo(keys[(insertion + 1)..]);
                _entities[insertion] = entity;
                keys[insertion] = key;
            }
        }
        catch { Dispose(); throw; }
        finally { if (rented is not null) ArrayPool<int>.Shared.Return(rented); }
    }

    internal ReadOnlySpan<IRoomEntity> Entities => _entities.AsSpan(0, _count);

    public void Dispose()
    {
        if (_count != 0) ArrayPool<IRoomEntity>.Shared.Return(_entities, clearArray: true);
    }
}

// a typed snapshot needs no buffer when the live list has no matching actor.
// Capture every member before callbacks can mutate the source or reenter a scan.
internal readonly ref struct RoomEntitySnapshot<T> where T : class
{
    private readonly T[]? _entities;
    private readonly int _count;

    internal RoomEntitySnapshot(List<IRoomEntity> source)
    {
        T[]? entities = null;
        int count = 0;
        foreach (var actor in source)
            if (actor is T match)
            {
                entities ??= ArrayPool<T>.Shared.Rent(source.Count);
                entities[count++] = match;
            }
        _entities = entities;
        _count = count;
    }

    internal ReadOnlySpan<T> Entities => _entities.AsSpan(0, _count);

    public void Dispose()
    {
        if (_entities is not null) ArrayPool<T>.Shared.Return(_entities, clearArray: true);
    }
}
