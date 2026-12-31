namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSeedTreeInitializationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool refilled in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x78);
                else root._seasonsGameplay!.LoadRoom(0x9e, 1);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var database = new SeedTreeDatabase(rooms.AssetRoot);
                var record = database.GetRoomRecords(0, rooms.CurrentRoom.Id).Single();
                // Isolate the source enemy from other room objects. It still
                // uses the ordinary allocator, state-zero pass and child PART slots.
                world.Clear();
                player.BeginCutsceneControl();
                world.DisableLinkCollisionsAndMenu();
                player.WarpTo(new(120, 104));
                database.SetRefilled(memory, record.RefillIndex, refilled);
                var seed = world.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d, Calls = 0 };
                world.Random.RestoreState(seed);
                var placement = ages ? Vector2.Zero : new Vector2(80, 48);
                world.AddEntity(SeedTreeController.Create(database, record, world, rooms.CurrentRoom, placement));
                world.ObjectGraphics.ClearResidentHeaders();
                int headerAddress = memory.FieldAddress("wLoadedObjectGfx");
                var native = SharedNativeEnemyReference(rooms, player, 0x5a);
                for (int i = 0; i < 16; i++) native.SetNativeByte(headerAddress + i, 0);
                int refillAddress = memory.FieldAddress("wSeedTreeRefilledBitset");
                native.SetNativeByte(refillAddress, memory.ReadField("wSeedTreeRefilledBitset"));
                if (ages) native.SetNativeByte(refillAddress + 1, memory.ReadField("wSeedTreeRefilledBitset", 1));
                native.SetNativeByte(memory.FieldAddress("wRoomStateModifier"), memory.ReadField("wRoomStateModifier"));
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native[0xd080] = 1; native[0xd081] = 0x5a; native[0xd082] = (byte)record.SubId;
                native[0xd08b] = (byte)placement.Y; native[0xd08d] = (byte)placement.X;
                var app = new ApplicationValidationFixture(root);
                for (int visit = 1; visit <= 3; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceEnemies(world.FrameCounter);
                    native.AdvanceParts();
                    var random = world.Random.CaptureState();
                    FailIf(random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95] ||
                        random.Calls != native.RandomCalls || random.Calls != 1,
                        $"{game}: native seed tree state-zero RNG, refilled {refilled}, visit {visit}: clone {random.Calls}, ROM {native.RandomCalls}.");
                    foreach (var tree in world.EntityAdapters<SeedTreeControllerRoomEntity>())
                    {
                        int slot = world.EnemySlots.IndexOf(tree), at = 0xd080 + slot * 256;
                        var captured = TasObjectSlots.Capture(session, player, true).Slots["enemy"][slot];
                        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                            FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                                $"{game}: seed tree controller actual {field} differs.");
                    }
                    var children = world.Entities<SeedOnTree>();
                    int[] slots = Enumerable.Range(0, 16).Select(i => 0xd0c0 + 0x100 * i)
                        .Where(at => native[at] != 0 && native[at + 1] == 0x10).ToArray();
                    FailIf(children.Count != slots.Length || children.Count != (refilled ? 3 : 0),
                        $"{game}: actual seed tree refill/child allocation differs.");
                    byte header = PartGraphicsHeaders.For(rooms.AssetRoot).Get(PartId.SeedOnTree);
                    FailIf(header != (ages ? 0x78 : 0x5c) ||
                        refilled && (!Enumerable.Range(0, 8).Any(i => memory.ReadWramByte(headerAddress + i * 2) == header) ||
                        !Enumerable.Range(0, 8).Any(i => native.ReadNativeByte(headerAddress + i * 2) == header)),
                        $"{game}: seed-on-tree cold part graphics header differs.");
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if ((native[slots[i]+0x1a]&0x80)!=0)
                        {
                            var physical=TasObjectSlots.Capture(session,player,true).Slots["part"][(slots[i]-0xd0c0)/256];
                            foreach(var (field,offset) in new (string,int)[] {("visible_flags",0x1a),("oam_flags",0x1c)})
                                FailIf(!physical.fields.TryGetValue(field,out var render)||Convert.ToInt32(render)!=native[slots[i]+offset],
                                    $"{game} actual seed part {field} differs.");
                        }
                        FailIf(!world.PartSlots.NativeEnabledKnown((slots[i] - 0xd0c0) / 256) ||
                            memory.ReadWramByte(slots[i]) != native[slots[i]] ||
                            children[i].Position != new Vector2(native[slots[i] + 13], native[slots[i] + 11]) ||
                            children[i].SeedType != native[slots[i] + 2], $"{game}: seed child position or type differs.");
                    }
                }
            });
    }
}
