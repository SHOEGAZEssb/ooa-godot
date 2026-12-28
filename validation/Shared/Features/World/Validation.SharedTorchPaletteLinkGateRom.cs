namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTileScannerAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                const int group = 4;
                int roomId = ages ? 0x4e : 0x2a, drop = ages ? 6 : 4;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear();
                var record = new DungeonMechanicDatabaseRecord(group, roomId, 0,
                    InteractionId.CreateObjectAtEachTileIndex, 4, PartId.RespawnableBush,
                    0x10 | drop, TriggerPredicate.None, true);
                var scanner = new RespawnableBushScannerRoomEntity(record, room, world.TryCreatePart);
                world.AddEntity(scanner);
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Rope);
                const int interaction = 0xd240, firstPart = 0xd0c0;
                native[interaction] = 1;
                native[interaction + 1] = InteractionId.CreateObjectAtEachTileIndex;
                native[interaction + 2] = 4;
                native[interaction + 11] = PartId.RespawnableBush;
                native[interaction + 13] = (byte)(0x10 | drop);
                byte previousScroll = world.RuntimeState.ReadField("wScrollMode");
                var previousText = world.TextActiveSource;
                world.RuntimeState.SetField("wScrollMode", 8);
                world.TextActiveSource = () => true;
                native[0xcd00] = 8; native[0xcba0] = 1;
                try
                {
                    for (int visit = 0; visit < 2; visit++)
                    {
                        native.AdvanceParts();
                        native.AdvanceInteractions(world.FrameCounter);
                        world.UpdateObjects(FixedUpdateClock.UpdateDelta, player);
                        var expected = new List<int>();
                        for (int slot = 0; slot < 16; slot++)
                        {
                            int address = firstPart + slot * 0x100;
                            var bush = world.PartSlots.Resolve(slot) as RespawnableBushRoomEntity;
                            bool occupied = native[address] != 0;
                            FailIf((bush is not null) != occupied,
                                $"{game}: tile-index scanner PART ${slot:x2} allocation differs at visit {visit}.");
                            if (bush is null) continue;
                            int packed = (native[address + 11] & 0xf0) | (native[address + 13] >> 4);
                            expected.Add(packed);
                            FailIf(native[address + 1] != PartId.RespawnableBush || native[address + 2] != bush.DropSubId ||
                                bush.PackedPosition != packed || bush.CollisionEnabled != (native[address + 4] != 0),
                                $"{game}: tile-index scanner PART ${slot:x2} initial state differs at visit {visit}.");
                        }
                        FailIf(native[interaction] != 0 || !scanner.Finished || scanner.BushCount != expected.Count ||
                            expected.Count != (ages ? 4 : 6),
                            $"{game}: original $c7 scanner must allocate all matching tiles then delete itself.");
                    }
                }
                finally
                {
                    world.RuntimeState.SetField("wScrollMode", previousScroll);
                    world.TextActiveSource = previousText;
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDarkRoomPartAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, roomId = ages ? 0xa8 : 0x39;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear();
                var data = LightableTorchDatabase.For(rooms.AssetRoot);
                var state = new DarkRoomState(room, data);
                // Declare the original nonzero duration encoding even with
                // subtype zero; native PART $08 copies it to permanent torches.
                var record = new DarkRoomDatabaseRecord(group, roomId, 0, DarkRoomDatabaseObjectKind.Handler,
                    PartId.DarkRoomHandler, 0, 0x50, 0, 0x50, 0, "", "partCode08");
                var handler = new DarkRoomHandlerRoomEntity(record, room, data, state, world);
                world.AddEntity(handler);
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Rope);
                const int parent = 0xd0c0;
                native[parent] = 1;
                native[parent + 1] = PartId.DarkRoomHandler;
                native[parent + 11] = 0x50;
                native[0xcbca] = 0;
                // Execute the same native PART pass for scroll, external palette
                // activity and the first update with both admission conditions met.
                var oldPalette = world.PaletteFadeActiveSource;
                var oldText = world.TextActiveSource;
                byte oldScroll = (byte)world.RuntimeState.ReadField("wScrollMode");
                bool fading = false;
                world.PaletteFadeActiveSource = () => fading;
                world.TextActiveSource = () => true;
                native[0xcba0] = 1;
                try
                {
                    foreach (var (scroll, palette) in new (byte, byte)[] { (8, 0), (1, 5), (1, 0), (1, 0) })
                    {
                        world.RuntimeState.SetField("wScrollMode", scroll);
                        native[0xcd00] = scroll;
                        native.SetNativeByte(0xc4ab, palette);
                        fading = palette != 0;
                        native.AdvanceParts();
                        world.UpdateObjects(FixedUpdateClock.UpdateDelta, player);
                        var expected = new List<int>();
                        for (int slot = 1; slot < 16; slot++)
                        {
                            int address = parent + slot * 0x100;
                            if (native[address] != 0 && native[address + 1] == PartId.LightableTorch)
                                expected.Add((native[address + 11] & 0xf0) | (native[address + 13] >> 4));
                        }
                        foreach (var torch in world.PartSlots.OccupiedSlots().Select(slot => slot.Entity).OfType<LightableTorchRoomEntity>())
                        {
                            int address = parent + world.PartSlots.RequireIndex(torch) * 0x100;
                            FailIf(torch.NativeSubId != native[address + 2] || torch.NativeCounter2 != native[address + 7] ||
                                torch.NativeCounter2 != 0x50,
                                $"{game}: permanent torch subtype/counter2 differs at native slot ${address:x4}.");
                        }
                        FailIf(handler.Initialized != (native[parent + 4] != 0) ||
                            state.TotalTorches != native[parent + 6] ||
                            !world.PartSlots.OccupiedSlots().Select(slot => slot.Entity).OfType<LightableTorchRoomEntity>()
                                .Select(torch => torch.PackedPosition).SequenceEqual(expected),
                            $"{game}: PART $08 admission differs: scroll={scroll}, palette={palette}.");
                    }
                    FailIf(!handler.Initialized || state.TotalTorches == 0,
                        $"{game}: fixture must exercise actual torch allocation after admission.");
                }
                finally
                {
                    world.PaletteFadeActiveSource = oldPalette;
                    world.TextActiveSource = oldText;
                    world.RuntimeState.SetField("wScrollMode", oldScroll);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedTorchPaletteLinkGateRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, roomId = ages ? 0xa8 : 0x39;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); player.ClearNativeItemParents();
                // Declared palette-thread fixture, on real dungeon layout.
                // Flatten the short path to isolate Link's palette admission.
                for (int x = 3; x <= 6; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, 72), 0xa0, 0, 0);
                player.WarpTo(new(72, 72)); player.Face(Vector2I.Right);
                var data = LightableTorchDatabase.For(rooms.AssetRoot);
                var fade = new DarkRoomState(room, data);
                var record = new DarkRoomDatabaseRecord(group, roomId, 0, DarkRoomDatabaseObjectKind.Handler,
                    PartId.DarkRoomHandler, 0, 0, 0, 0, 0, "", "partCode08");
                world.AddEntity(new DarkRoomHandlerRoomEntity(record, room, data, fade, world));
                fade.BeginBrighten(data.PartialDarkParameter);
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Rope);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(0xc4ae, (byte)data.FullDarkParameter);
                // Execute original brightenRoomLightly; no prescribed wait.
                SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(ages ? 0x3338 : 0x31f7, bank: 0);
                var app = new ApplicationValidationFixture(root);
                int visits = 0;
                while (native.ReadNativeByte(0xc4ab) != 0 && visits++ < 32)
                {
                    native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                    native.AdvancePaletteThread();
                    app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                        player.PrecisePosition != new Vector2(72, 72) || fade.FadeActive != (native.ReadNativeByte(0xc4ab) != 0),
                        $"{game}: native torch fade visit {visits}: Link {player.PrecisePosition}, active {fade.FadeActive}/{native.ReadNativeByte(0xc4ab)}.");
                }
                FailIf(visits == 0 || native.ReadNativeByte(0xc4ab) != 0 || fade.FadeActive,
                    $"{game}: native partial brightening did not complete.");
                native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                    player.PrecisePosition == new Vector2(72, 72),
                    $"{game}: Link did not resume movement on the first update after palette completion.");
            });
    }
}
