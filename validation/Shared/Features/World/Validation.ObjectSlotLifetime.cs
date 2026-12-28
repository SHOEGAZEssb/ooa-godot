namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateObjectSlotLifetime()
    {
        foreach (ObjectSlotPool pool in new ObjectSlotPool[] { new PartSlotPool(), new InteractionSlotPool(() => 0) })
        {
            int first = pool is InteractionSlotPool ? 2 : 0;
            var old = new EnemySlotLifetimeProbe();
            var successor = new EnemySlotLifetimeProbe();
            FailIf(pool.FindFree() != first, "Native PART/INTERACTION allocation must start at its source page.");
            pool.Bind(old, first);
            old.Finished = true;
            FailIf(pool.FindFree() != first || pool.Resolve(first) is not null || pool.At(first) != old,
                "Native deletion must free the page before presentation cleanup.");
            pool.Bind(successor, first);
            FailIf(pool.Release(old) != -1 || pool.Resolve(first) != successor,
                "Cleaning an old presentation must not release its same-page successor.");
            bool rejected = false;
            try { pool.Bind(new EnemySlotLifetimeProbe(), first); }
            catch (InvalidOperationException) { rejected = true; }
            FailIf(!rejected || pool.Resolve(first) != successor,
                "A live native page must reject duplicate ownership without replacing its actor.");

            pool.Clear();
            var parent = new EnemySlotLifetimeProbe();
            pool.Bind(parent, 5);
            var visited = new List<int>();
            foreach (var slot in pool.OccupiedSlots())
            {
                visited.Add(slot.Index);
                if (slot.Entity != parent) continue;
                pool.Bind(new EnemySlotLifetimeProbe(), first);
                pool.Bind(new EnemySlotLifetimeProbe(), 6);
            }
            FailIf(!visited.SequenceEqual(new[] { 5, 6 }),
                "Native slot walks must see later births now and defer earlier births until the next pass.");
        }

        var interactions = new InteractionSlotPool(() => 0);
        for (int index = 2; index < 16; index++) interactions.Bind(new EnemySlotLifetimeProbe(), index);
        FailIf(interactions.FindFree() != -1 || interactions.At(0) is not null || interactions.At(1) is not null,
            "Reserved INTERACTION$d0/$d1 must never satisfy a full dynamic allocation.");
        interactions.Bind(new EnemySlotLifetimeProbe(), 1);
        FailIf(interactions.Resolve(1) is null, "An explicit reserved interaction allocation must still bind its source page.");
        interactions.Clear();
        var lever = new EnemySlotLifetimeProbe();
        var connection = new EnemySlotLifetimeProbe();
        interactions.Bind(lever, 5); interactions.Bind(connection, 2);
        interactions.Swap(lever, connection);
        FailIf(interactions.RequireIndex(lever) != 2 || interactions.Resolve(5) != connection,
            "lever.s must exchange parent/connection roles without reconstructing either actor.");
        interactions.Release(connection);
        interactions.WriteCounter2(5, 0x38);
        try
        {
            interactions.Bind(new EnemySlotLifetimeProbe(), 5);
            throw new InvalidOperationException("INTERACTION $d5 accepted a retained $47 byte without an alias owner.");
        }
        catch (NotSupportedException) { }
        FailIf(interactions.At(5) is not null, "A rejected INTERACTION alias left the page occupied.");
        var next = new NativeCategoryProbe(NativeObjectPool.Interaction);
        interactions.Bind(next, 5);
        FailIf(next.Counter2 != 0x38,
            "A new INTERACTION must receive its retained counter2 byte exactly once at allocation.");
        interactions.WriteCounter2(5, 0x20);
        FailIf(next.Counter2 != 0x20, "An occupied INTERACTION page must forward the counter2 write to its current owner.");
        interactions.Release(next);
        var later = new NativeCategoryProbe(NativeObjectPool.Interaction);
        interactions.Bind(later, 5);
        FailIf(later.Counter2 != 0, "Slot reuse must not replay an already delivered alias write.");
        interactions.Release(later);
        interactions.WriteCounter2(5, 0x42);
        interactions.Clear();
        interactions.Bind(later, 5);
        FailIf(later.Counter2 != 0 || interactions.FindFree() != 2,
            "Room clearing must clear both interaction ownership and retained counter2 aliases.");

        var parts = new PartSlotPool();
        for (int index = 0; index < 15; index++) parts.Bind(new EnemySlotLifetimeProbe(), index);
        bool overflow = false;
        try { parts.CanAllocate(2); }
        catch (NotSupportedException error) { overflow = error.Message.Contains("$e0c0"); }
        FailIf(!parts.CanAllocate(1) || !overflow,
            "checkBPartSlotsAvailable must distinguish its last free page from the unsupported $e0c0 overflow.");
        parts.Bind(new EnemySlotLifetimeProbe(), 15);
        FailIf(parts.CanAllocate(1) || parts.FindFree() != -1,
            "A full native PART pool must fail allocation without changing ownership.");
    }
}
