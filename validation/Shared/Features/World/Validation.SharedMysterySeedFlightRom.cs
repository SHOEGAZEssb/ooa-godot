namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMysterySeedFlightRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(1, 0x80);
                else root._seasonsGameplay!.LoadRoom(0x9e, 1);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var database = new SeedTreeDatabase(rooms.AssetRoot);
                var record = database.GetRoomRecords(room.Group, room.Id).Single();
                world.Clear();
                player.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                FailIf(player.Inventory.HasTreasure(TreasureId.MysterySeeds),
                    $"{game}: flight fixture requires first Mystery Seed pickup.");
                database.SetRefilled(memory, record.RefillIndex, true);
                var placement = ages ? Vector2.Zero : new Vector2(80, 48);
                world.AddEntity(SeedTreeController.Create(database, record, world, room, placement));
                var native = SharedNativeEnemyReference(rooms, player, 0x5a);
                int refillAddress = memory.FieldAddress("wSeedTreeRefilledBitset");
                native.SetNativeByte(refillAddress, memory.ReadField("wSeedTreeRefilledBitset"));
                if (ages) native.SetNativeByte(refillAddress + 1, memory.ReadField("wSeedTreeRefilledBitset", 1));
                native.SetNativeByte(memory.FieldAddress("wRoomStateModifier"), memory.ReadField("wRoomStateModifier"));
                native[0xd080] = 1; native[0xd081] = 0x5a; native[0xd082] = (byte)record.SubId;
                native[0xd08b] = (byte)placement.Y; native[0xd08d] = (byte)placement.X;
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                var seed = world.Entities<SeedOnTree>()[1];
                var adapter = world.EntityAdapters<SeedOnTreeRoomEntity>().Single(actor => actor.Node == seed);
                int at = 0xd0c0 + 0x100 * world.PartSlots.RequireIndex(adapter);
                Vector2 point = seed.Position;
                var link = point + new Vector2(-25, -8);
                player.WarpTo(link);
                native.Word(0xd00c, (int)link.X * 256); native.Word(0xd00a, (int)link.Y * 256);
                // PART $10 radius $03; sword arc radius X=$06,Y=$09. The
                // negative X edge at -9 is inclusive in the native scan.
                Vector2 strike = point + new Vector2(-9, -11);
                const int item = 0xd600;
                native[item] = 1; native[item + 1] = TreasureId.Sword;
                native[item + 0x24] = 0x84; native[item + 0x26] = 9; native[item + 0x27] = 6;
                native[item + 0x28] = 0xfe; native[item + 0x29] = 0x7e;
                native[item + 0x0b] = (byte)strike.Y; native[item + 0x0d] = (byte)strike.X; native[item + 0x0f] = 0xfe;
                native.CheckEnemyAndPartCollisions();
                native[item + 0x24] = 0;
                var hitbox = new Rect2(strike - new Vector2(6, 9), new Vector2(12, 18));
                FailIf(world.ApplySwordHit(hitbox, link), $"{game}: seed contact cannot set sword enemy contact.");
                world.ResolvePostObjectCollisions(player);
                FailIf(native[at + 0x29] != 0 || seed.State != SeedOnTreeState.Perched,
                    $"{game}: negative-edge collision must mark the part without executing its handler.");
                for (int visit = 1; visit <= 90; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceParts();
                    byte state = native[at + 4]; byte substate = native[at + 5];
                    var expected = state switch
                    {
                        3 => SeedOnTreeState.Fallen,
                        4 when substate == 0 => SeedOnTreeState.AwaitingCollection,
                        4 => SeedOnTreeState.AwaitingIntroText,
                        _ => SeedOnTreeState.Perched
                    };
                    FailIf(!world.PartSlots.NativeEnabledKnown((at - 0xd0c0) / 256) || memory.ReadWramByte(at) != native[at] ||
                        seed.State != expected || seed.PrecisePosition != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f) ||
                        seed.ZFixed != unchecked((short)native.Word(at + 14)) || seed.Angle != native[at + 9] ||
                        seed.Visible != ((native[at + 0x1a] & 0x80) != 0),
                        $"{game}: seed flight update {visit}: state {seed.State}/{state}:{substate}, XY {seed.PrecisePosition}/{native.Word(at + 12) / 256f},{native.Word(at + 10) / 256f}, Z {seed.ZFixed}/{unchecked((short)native.Word(at + 14))}, angle {seed.Angle}/{native[at + 9]}.");
                    bool nativeText = native.ReadNativeByte(0xcba0) != 0;
                    FailIf(root._scene.Dialogue.IsOpen != nativeText, $"{game}: Mystery Seed textbox opened on a different native update {visit}.");
                    if (nativeText)
                    {
                        FailIf(!player.Inventory.HasTreasure(TreasureId.MysterySeeds), $"{game}: first collection must grant the seed type alongside its textbox.");
                        return;
                    }
                }
                throw new InvalidOperationException($"{game}: seed flight never reached its source pickup textbox.");
            });
    }
}
