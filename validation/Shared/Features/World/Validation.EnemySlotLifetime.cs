namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateEnemySlotLifetime()
    {
        var pool = new EnemySlotPool();
        var parent = new EnemySlotLifetimeProbe();
        var earlier = new EnemySlotLifetimeProbe();
        var later = new EnemySlotLifetimeProbe();
        pool.Reserve(0);
        pool.Bind(parent,5);
        var visited = new List<int>();
        // bank0.updateEnemies reads live ascending pages, not a creation-order snapshot.
        foreach (var slot in pool.OccupiedSlots())
        {
            visited.Add(slot.Index);
            if (!ReferenceEquals(slot.Entity,parent)) continue;
            pool.Bind(earlier,1);
            pool.Bind(later,6);
        }
        FailIf(!visited.SequenceEqual(new[] {5,6}) ||
            !pool.OccupiedSlots().Select(slot => slot.Index).SequenceEqual(new[] {1,5,6}),
            "updateEnemies must visit a later birth now and an earlier reused page on the next pass.");
        parent.Finished = true;
        FailIf(pool.Resolve(5) is not null || !pool.IsReserved(5),
            "A finished handler must stop resolving before its physical ENEMY slot is released.");
        pool.Release(parent);
        FailIf(pool.FindFree(5)!=5 || pool.IndexOf(parent)!=-1 || earlier.Slot!=1 || later.Slot!=6,
            "Releasing ENEMY$d5 must not move either remaining native page.");
        for (int slot=0;slot<16;slot++) pool.Reserve(slot);
        FailIf(pool.FindFree()!=-1 || pool.ReservedCount!=16,
            "getFreeEnemySlot must reject sixteen reserved pages, including slots without presenters.");

        pool.Clear();
        pool.Reserve(0); pool.Bind(earlier,5); pool.BeginScroll(); pool.Reserve(2);
        pool.ClearOutgoingReservations();
        FailIf(pool.IsReserved(0) || !pool.IsReserved(2) || pool.Resolve(5)!=earlier,
            "clearEnemiesWithEnabled2 must release outgoing unowned reservations while preserving incoming reservations and retained occupants.");
        pool.Release(earlier);
        pool.Bind(later,5);
        FailIf(pool.Resolve(5)!=later || later.Slot!=5 || pool.Release(earlier)!=-1 ||
            pool.At(5)!=later || !pool.IsReserved(5),
            "An ENEMY related-object pointer must resolve the current occupant after same-page replacement; late retirement must not release its successor.");

        pool.Clear();
        parent.Finished = false; parent.Counter1 = 0x38; parent.RetainsCounter1AfterDeletion = true;
        pool.Bind(parent,3);
        parent.Releasing = () => FailIf(!pool.IsReserved(3) || pool.At(3) is not null,
            "Native ENEMY retirement must keep its allocation reserved while releasing the old actor's native binding.");
        pool.Retire(parent);
        bool rejected = false;
        try { pool.Bind(null,3); }
        catch (NotSupportedException error) { rejected = error.Message.Contains("counter1=$38"); }
        FailIf(!rejected || pool.IsReserved(3),
            "fireballShooter_state9's retained counter1 must diagnose an unsupported successor without consuming the page.");
        pool.Bind(later,3);
        FailIf(later.Counter1!=0x38 || pool.Resolve(3)!=later,
            "A supported ENEMY successor must inherit fireballShooter_state9's retained counter1 exactly once.");
        later.RetainsCounter1AfterDeletion = true; later.Counter1 = 0x44;
        pool.Retire(later); pool.ClearRetainedCounter(3); pool.Bind(earlier,3);
        FailIf(earlier.Counter1!=0,
            "clearEnemiesWithEnabled2 must clear retained ENEMY counter bytes before reuse.");
        rejected = false;
        try { pool.Bind(earlier,4); }
        catch (InvalidOperationException) { rejected = true; }
        FailIf(!rejected || pool.IsReserved(4) || pool.IndexOf(earlier)!=3,
            "One native ENEMY actor must not acquire a second physical slot.");
    }
}
