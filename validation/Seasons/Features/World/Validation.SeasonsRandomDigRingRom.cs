namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsRandomDigRingRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var world = s.Entities;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.EquipA(0);
            s.Inventory.EquipB(0);
            foreach (var (group, room) in new[] { (0, 0x82), (1, 0x40) })
            foreach (bool collected in new[] { false, true })
            foreach (bool full in new[] { false, true })
            {
                const int parent = 0xd240, child = 0xd340;
                string where = $"Seasons ${group}:${room:x2} random dig ring, full={full}, collected={collected}";
                s.Save.SetRoomFlag(group, room, OracleSaveData.RoomFlagItem, collected);
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(new(72, 72));
                s.Link.Face(Vector2I.Up);
                s.Transitions.ResetCamera();
                var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom[0xcc2d] = (byte)group;
                rom[0xcd00] = 1;
                rom.GeneratePlacementBuffer();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                var producer = world.InteractionSlots.Resolve(2);
                FailIf(producer is not SeasonsTriggeredRingRoomEntity || rom[parent + 1] != 0x6b ||
                    rom[parent + 2] != 0x18, where + ": native source did not allocate the ring producer.");
                // Isolate this real placement from enemies whose own RNG paths have separate coverage.
                foreach (var actor in world.EntityAdapters<IRoomEntity>().Where(actor => actor != producer).ToArray())
                    world.RetireEntity(actor);
                for (int i = 0; i < 16; i++) rom[0xd080 + i * 256] = 0;
                var treasure = world.Treasures.GetObject(TreasureId.Ring, 3);
                rom.SetResidentObjectGraphics(1, InteractionGraphicsHeaders.For(s.Rooms.AssetRoot).Get(InteractionId.Treasure, treasure.Graphic));
                var seed = world.Random.CaptureState() with { Rng1 = 0x1c, Rng2 = 0x13 };
                world.Random.RestoreState(seed);
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                int calls = rom.RandomCalls;
                var fillers = new List<IRoomEntity>();
                if (full)
                {
                    // Preserve initialized occupants while the native state-zero producer still runs.
                    s.Memory.SetField("wDisabledObjects", 2);
                    rom[0xcc8a] = 2;
                    for (int i = 3; i < 16; i++)
                    {
                        fillers.Add(world.AddEntity(new NativeCategoryProbe(NativeObjectPool.Interaction)));
                        rom[0xd040 + i * 256] = rom[0xd044 + i * 256] = 1;
                    }
                }
                int ticks = 0;
                void Step(int count) => app.Step(count, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    ticks++;
                    rom.AdvanceInteractions(world.FrameCounter);
                    var current = world.Random.CaptureState();
                    FailIf(current.Rng1 != rom[0xff94] || current.Rng2 != rom[0xff95] ||
                        current.Calls - seed.Calls != rom.RandomCalls - calls,
                        where + $": RNG at update {ticks} differs.");
                    FailIf((world.InteractionSlots.Resolve(2) is SeasonsTriggeredRingRoomEntity) != (rom[parent] != 0),
                        where + $": producer lifetime differs at {ticks}.");
                    var ring = world.Entities<GroundTreasurePickup>().SingleOrDefault();
                    FailIf((ring is not null) != (rom[child] != 0 && rom[child + 1] == 0x60),
                        where + $": child lifetime differs at {ticks}.");
                    if (ring is not null)
                    {
                        FailIf(world.InteractionSlot(ring) != 3 || ring.Record.SpawnMode != TreasureSpawnMode.Buried ||
                            (ring.Record.InventoryParameter | 0x40) != rom[child + 0x38] ||
                            s.Memory.ReadWramByte(child + 0x38) != rom[child + 0x38] ||
                            (int)ring.State != rom[child + 4] || ring.SpawnSubstate != rom[child + 5] ||
                            ring.Position != new Vector2(rom[child + 13], rom[child + 11]) ||
                            ring.Visible != ((rom[child + 0x1a] & 0x80) != 0),
                            where + $": shared buried treasure state or ring override differs at {ticks}.");
                    }
                });
                Step(3);
                if (full)
                {
                    foreach (var filler in fillers) world.RetireEntity(filler);
                    for (int i = 3; i < 16; i++)
                        rom[0xd040 + i * 256] = rom[0xd044 + i * 256] = 0;
                    s.Memory.SetField("wDisabledObjects", 0);
                    rom[0xcc8a] = 0;
                }
                Step(3);
                int expected = collected ? 0 : full ? 4 : 1;
                FailIf(rom.RandomCalls - calls != expected ||
                    (world.Entities<GroundTreasurePickup>().Count == 1) == collected,
                    where + ": expected native retry/collected behavior.");
            }
        });
    }
}
