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
                            FailIf(world.PartSlots.ReadPublishedEnabled(bush) != native[address] ||
                                native[address + 1] != PartId.RespawnableBush || native[address + 2] != bush.DropSubId ||
                                bush.NativeState != native[address + 4] || bush.Counter != native[address + 6] ||
                                bush.NativeHitPending != ((native[address + 0x2a] & 0x80) != 0) ||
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
                            FailIf(!world.PartSlots.NativeEnabledKnown((address - parent) / 256) ||
                                rooms.RuntimeState.ReadWramByte(address) != native[address] ||
                                torch.NativeSubId != native[address + 2] || torch.NativeCounter2 != native[address + 7] ||
                                torch.NativeCounter2 != 0x50,
                                $"{game}: permanent torch subtype/counter2 differs at native slot ${address:x4}.");
                        }
                        FailIf(!world.PartSlots.NativeEnabledKnown(0) || rooms.RuntimeState.ReadWramByte(parent) != native[parent] ||
                            handler.NativeSubId != native[parent + 2] ||
                            handler.Initialized != (native[parent + 4] != 0) ||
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
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                world.Clear();
                // Production scanner allocator corresponds to source
                // objectData_makeAllTorchesLightable's ordinary placement.
                FailIf(!world.TryCreateLightableTorchScanner(new LightableTorchState()),
                    "Shared source scanner allocation must succeed.");
                var scanner = world.Entities<LightableTorchScannerRoomEntity>().Single();
                int slot = world.InteractionSlots.RequireIndex(scanner);
                int at = 0xd040 + slot * 256;
                var player = root._scene.Player;
                var native = new BraceletRom(rooms.CurrentRoom,player.PrecisePosition,0,0xff,game:game);
                native.LoadSave(rooms.SaveData);
                // Both pinned ROM substreams are f2 c7 08 06 10 fe.
                // Use the ordinary root terminator in this isolated parser.
                native.ParseObjectStream([0xf2,0xc7,0x08,0x06,0x10,0xff]);
                var fields = TasObjectSlots.Capture(session,player,true).Slots["interaction"][slot].fields;
                foreach (var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                    FailIf(!fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != native[at+offset],
                        $"{game}: shared layout scanner {name} {value}/{native[at+offset]} differs from actual source parser at {at:x4}; native scanners={string.Join(",",Enumerable.Range(0,16).Where(i=>native[0xd041+i*256]==0xc7))}.");
            });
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
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Rope);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                var app = new ApplicationValidationFixture(root);
                void CompareMotion(string phase)
                {
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                    FailIf(!slot.fields.TryGetValue("angle", out var angle) || angle is not int a || a != native[0xd009] ||
                        !slot.fields.TryGetValue("speed", out var speed) || speed is not int s || s != native[0xd010] ||
                        !slot.fields.TryGetValue("var33", out var walls) || walls is not int w || w != native[0xd033] ||
                        !slot.fields.TryGetValue("visible_flags", out var visibility) || visibility is not int v || v != native[0xd01a],
                        $"{game}: {phase} native Link motion/wall/visibility registers differ.");
                }
                // First admit ordinary motion in both engines. The palette
                // return must then preserve a real nonzero speed, not an
                // uninitialized stationary register.
                native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                CompareMotion("before palette");
                var frozenPosition = new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f);
                FailIf(native[0xd010] == 0 || player.PrecisePosition != frozenPosition || frozenPosition == new Vector2(72, 72),
                    $"{game}: palette fixture must first publish actual movement.");
                world.AddEntity(new DarkRoomHandlerRoomEntity(record, room, data, fade, world));
                fade.BeginBrighten(data.PartialDarkParameter);
                native.SetNativeByte(0xc4ae, (byte)data.FullDarkParameter);
                // Execute original brightenRoomLightly; no prescribed wait.
                SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(ages ? 0x3338 : 0x31f7, bank: 0);
                int visits = 0;
                while (native.ReadNativeByte(0xc4ab) != 0 && visits++ < 32)
                {
                    native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                    native.AdvancePaletteThread();
                    app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                    CompareMotion("during palette");
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                        player.PrecisePosition != frozenPosition || fade.FadeActive != (native.ReadNativeByte(0xc4ab) != 0),
                        $"{game}: native torch fade visit {visits}: Link {player.PrecisePosition}, active {fade.FadeActive}/{native.ReadNativeByte(0xc4ab)}.");
                }
                FailIf(visits == 0 || native.ReadNativeByte(0xc4ab) != 0 || fade.FadeActive,
                    $"{game}: native partial brightening did not complete.");
                native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                CompareMotion("after palette");
                FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                    player.PrecisePosition == frozenPosition,
                    $"{game}: Link did not resume movement on the first update after palette completion.");
                // A standalone native white fade uses a different owner
                // than the room's dark-torch handler. The real mode-one
                // thread must retain the previous Link physical registers.
                frozenPosition = player.PrecisePosition;
                session.Transitions.BeginNativeWhiteFade(true);
                SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(ages ? 0x326c : 0x3144, bank: 0);
                for (int visit = 0; visit < 4; visit++)
                {
                    FailIf(session.Transitions.NativePaletteThreadMode != native.ReadNativeByte(0xc4ab),
                        $"{game}: shared white fade mode differs before Link dispatch.");
                    native.UpdateCombatFrame(world.FrameCounter + 1, 0x20);
                    app.StepLogicalUpdates(1, Vector2.Left, batched: batched);
                    CompareMotion("during native white fade");
                    FailIf(player.PrecisePosition != frozenPosition ||
                        player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                        $"{game}: original white fade must freeze Link despite reversed input.");
                    native.AdvancePaletteThread();
                    session.Transitions.AdvanceNativeWhiteFade();
                }
                // Restore the declared fixture after the observed source visits.
                session.Transitions.CancelNativeWhiteFade();
                native.SetNativeByte(0xc4ab, 0);
                frozenPosition = player.PrecisePosition;
                root._scene.Dialogue.ShowMessage("Native movement text gate.", player.Position.Y);
                native[0xcba0] = 1;
                for (int visit = 0; visit < 4; visit++)
                {
                    native.UpdateCombatFrame(world.FrameCounter + 1, 0x20);
                    app.StepLogicalUpdates(1, Vector2.Left, batched: batched);
                    CompareMotion("during text");
                    FailIf(player.PrecisePosition != frozenPosition ||
                        player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                        $"{game}: original text gate must retain the previous motion and position despite reversed input.");
                }
                root._scene.Dialogue.Close(); native[0xcba0] = 0;
                native.UpdateCombatFrame(world.FrameCounter + 1, 0x20);
                app.StepLogicalUpdates(1, Vector2.Left, batched: batched);
                CompareMotion("after text");
                FailIf(player.PrecisePosition == frozenPosition ||
                    player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                    $"{game}: Link must accept the reversed input on the first visit after text closes.");
            });
    }
}
