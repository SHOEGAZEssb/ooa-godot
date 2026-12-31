namespace Oracles;

public sealed partial class ValidationRoot
{
    // keep the longer trajectory comparisons in the existing dungeon
    // fixtures, but isolate one real source state-zero visit so neither
    // actor state nor RNG can be supplied by the other implementation.
    [Godot.IgnoreMember]
    private void ValidateIndependentEnemyStateZeroRng()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                foreach (var (group, room, id) in ages
                    ? new[] { (4, 0x27, EnemyId.Thwomp), (4, 0xa8, EnemyId.Spark) }
                    : new[] { (6, 0x1d, EnemyId.Thwimp), (6, 0x1e, EnemyId.Thwomp),
                        (4, 0x23, EnemyId.Spark), (4, 0x25, EnemyId.PolsVoice) })
                {
                    if (ages) root.LoadDebugRoom(group, room);
                    else root._seasonsGameplay!.DebugTravel(group, room);
                    player.WarpTo(new(120, 120));
                    world.DisableLinkCollisionsAndMenu();
                    var native = SharedNativeEnemyReference(rooms, player, id);
                    if (ages) native[0xcc05] = 2;
                    native[0xcd00] = 0;
                    native.GeneratePlacementBuffer();
                    native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, room));
                    // both independent source parsers ran. Retire only the
                    // unrelated actors; keep selected physical page indices.
                    var slots = world.EnemySlots.OccupiedSlots().Where(entry =>
                        entry.Entity is ITasEnemySlotIdentity { Source: { } identity } &&
                        identity.Id == id).ToArray();
                    FailIf(slots.Length == 0, $"{game} {group:x}:{room:x2}: no ENEMY ${id:x2} state-zero fixture.");
                    foreach (var entity in world.EntityAdapters<IRoomEntity>()
                        .Where(entity => slots.All(entry => entry.Entity != entity)).ToArray())
                        world.RetireEntity(entity);
                    for (int page = 0; page < 16; page++)
                    {
                        int at = 0xd080 + page * 256;
                        bool expected = native[at] != 0 && native[at + 1] == id;
                        FailIf(expected != slots.Any(entry => entry.Index == page),
                            $"{game} native ENEMY ${id:x2} source allocation mismatch at ${at:x4}.");
                        if (!expected) native[at] = 0;
                    }
                    // seed once from fixture constants after original room
                    // parsing. The reference owns all subsequent RNG writes.
                    const byte rng1 = 0x39, rng2 = 0x87;
                    var staged = world.Random.CaptureState() with { Rng1 = rng1, Rng2 = rng2 };
                    world.Random.RestoreState(staged);
                    native[0xff94] = rng1; native[0xff95] = rng2;
                    int nativeCalls = native.RandomCalls;
                    int frame = world.IncrementNativeFrameCounter();
                    foreach (var (entity, index) in slots)
                        FailIf(entity.Node is not EnemyCharacter { InitializationPending: true } ||
                            native[0xd084 + index * 256] != 0, "Both source allocations must precede state zero.");
                    native[0xcd00] = 1;
                    native.AdvanceEnemies(frame);
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext()) { }
                    var result = world.Random.CaptureState();
                    FailIf(result.Rng1 != native[0xff94] || result.Rng2 != native[0xff95] ||
                        result.Calls - staged.Calls != native.RandomCalls - nativeCalls ||
                        native.RandomCalls - nativeCalls < slots.Length,
                        $"{game} ENEMY ${id:x2} state-zero RNG/calls differ from the independently advanced ROM.");
                    foreach (var (entity, index) in slots)
                    {
                        int at = 0xd080 + index * 256;
                        var enemy = (EnemyCharacter)entity.Node;
                        FailIf(enemy.InitializationPending || native[at + 4] == 0 ||
                            enemy.NativeStandardRandom != native[at + 0x3d],
                            $"{game} ENEMY ${id:x2} ${at:x4} var3d {enemy.NativeStandardRandom}/{native[at + 0x3d]} differs.");
                    }
                }
            });
    }
}
