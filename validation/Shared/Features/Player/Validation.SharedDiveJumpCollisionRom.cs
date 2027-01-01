namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedIceSwimReturnRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            CheckEdge(new(40, 114), vertical: false);
            if (game == OracleGame.Seasons && !batched)
            {
                CheckEdge(new(120, 68), vertical: true);
                CheckEdge(new(72, 114), vertical: false, startInWater: true);
            }

            void CheckEdge(Vector2 start, bool vertical, bool startInWater = false)
            {
                const int winter = 3, slideUpdates = 60, idleUpdates = 20, returnUpdates = 60;
                int outwardUpdates = startInWater ? idleUpdates : slideUpdates;
                if (game == OracleGame.Seasons) root._seasonsGameplay!.LoadRoom(0xa9, winter, group: 0);
                else root.LoadDebugRoom(0, 0x33);
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var memory = session.Rooms.RuntimeState;
                var link = root._scene.Player;
                session.Entities.Clear();
                session.Inventory.GiveTreasure(TreasureId.Flippers, 1);
                if (game == OracleGame.Ages)
                {
                    // staged Ages overworld edge at x=$40, matching the Seasons lower bank.
                    for (int y = 6; y <= 7; y++)
                    for (int x = 0; x < room.WidthInTiles; x++)
                        room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8),
                            (byte)(x < 4 ? 0xea : 0xfa), (byte)(x < 4 ? 0 : 0x10), 0);
                }
                link.WarpTo(start);
                link.Face(vertical ? Vector2I.Down : Vector2I.Right);
                var rom = new BraceletRom(room, start, vertical ? ObjectDirection.Down : ObjectDirection.Right,
                    0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xd009] = 0xff;
                rom[0xcd00] = 1;
                if (game == OracleGame.Seasons) rom[0xcc32] = winter;
                var app = new ApplicationValidationFixture(root);
                int update = 0, firstReturn = 0;
                string context = $"{game} ice at {start}, batched={batched}";
                void Step(int count, Vector2 direction, int keys)
                {
                    app.Step(count, direction, batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(++update, keys);
                        var expected = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
                        int swim = rom[0xcc5d];
                        int slippery = rom.ReadNativeByte(memory.FieldAddress("wIsTileSlippery"));
                        if (update > outwardUpdates && slippery != 0 && firstReturn == 0) firstReturn = update;
                        FailIf(link.PrecisePosition != expected || link.TopDownSwimmingState != swim ||
                            memory.ReadField("wIsTileSlippery") != slippery ||
                            link.NativeDispatchAngle(1) != rom[0xd009] || link.NativeDispatchSpeed(1) != rom[0xd010],
                            $"{context} update {update}: XY {link.PrecisePosition}/{expected}, swim {link.TopDownSwimmingState}/{swim}, angle {link.NativeDispatchAngle(1)}/{rom[0xd009]}, speed {link.NativeDispatchSpeed(1)}/{rom[0xd010]}.");
                        var phase = link.NativeGroundConvergence;
                        var stroke = link.NativeFlipperConvergence;
                        FailIf((phase?.Phase ?? stroke?.Phase) != rom[0xd012] ||
                            (phase?.Interval ?? stroke?.Interval) != rom[0xd013] ||
                            (link.NativeGroundTargetSpeed ?? stroke?.TargetSpeed) != rom[0xd011],
                            $"{context} update {update}: velocity phase {phase?.Phase ?? stroke?.Phase}/{rom[0xd012]}, interval {phase?.Interval ?? stroke?.Interval}/{rom[0xd013]}, target {link.NativeGroundTargetSpeed ?? stroke?.TargetSpeed}/{rom[0xd011]}.");
                    });
                }
                if (startInWater) Step(outwardUpdates, Vector2.Zero, 0);
                else Step(outwardUpdates, vertical ? Vector2.Down : Vector2.Right, vertical ? 0x80 : 0x10);
                FailIf(!link.TopDownSwimming, $"{context}: expected to be swimming before returning to ice.");
                Step(returnUpdates, vertical ? Vector2.Up : Vector2.Left, vertical ? 0x40 : 0x20);
                FailIf(firstReturn == 0 || firstReturn >= update || link.TopDownSwimming ||
                    memory.ReadField("wIsTileSlippery") == 0, $"{context}: expected continued movement on ice.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedSwimmingScreenBoundaryRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(4, 0x80);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                session.Entities.Clear();
                session.Inventory.GiveTreasure(TreasureId.Flippers, 0);
                var types = TilePropertyDatabase.For(rooms.AssetRoot);
                byte water = (byte)Enumerable.Range(0, 256).First(tile =>
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Water &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.Water);
                for (int y = 0; y < room.HeightInTiles; y++)
                for (int x = 0; x < room.WidthInTiles; x++)
                    room.SetPositionTileAndCollision(new Vector2(x * 16 + 8, y * 16 + 8), water, 0x10, 0);

                player.WarpTo(new(80, 64));
                player.AdvanceTopDownSwimmingUpdateForValidation(Vector2.Right, entryAngle: 8);
                for (int i = 0; i < 12; i++)
                    player.AdvanceTopDownSwimmingUpdateForValidation(Vector2.Right);
                FailIf(!player.TopDownSwimming || player.TopDownSwimAngle != 8 || player.TopDownSwimSpeedRaw == 0,
                    $"{game}: expected rightward swimming momentum.");

                // The native edge clamps Link even while coasting, but only
                // wLinkAngle (current input), not the swimmer's own angle, admits the transition.
                foreach (byte angle in new byte[] { 0xff, 8 })
                {
                    player.SetScreenTransitionBoundaryCoordinate(true, room.Width - 5);
                    var start = player.PrecisePosition;
                    var native = new BraceletRom(room, start, 1, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    native.SetNativeByte(memory.FieldAddress("wLinkAngle"), angle);
                    native[0xcd00] = 1; native[0xcd04] = 2;
                    native[0xcd0c] = (byte)(room.Width - 6);
                    native[0xcd0d] = (byte)ScreenBoundaryController.Bottom(room);
                    memory.SetField("wLinkAngle", angle);
                    memory.SetField("wScrollMode", 1);
                    memory.SetField("wScreenTransitionState", 2);
                    memory.SetField("wScreenTransitionDirection", 0);
                    memory.SetField("wScreenTransitionDelay", 0);
                    memory.SetField("wDisableScreenTransitions", 0);
                    native.AdvanceScreenBoundary();
                    new ScreenBoundaryController(memory).Sample(player, room);
                    var expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                    FailIf(native[0xcd04] != (angle == 8 ? 3 : 2) ||
                        memory.ReadField("wScreenTransitionState") != native[0xcd04] ||
                        memory.ReadField("wScreenTransitionDirection") != native[0xcd02] ||
                        player.PrecisePosition != expected,
                        $"{game}: swimmer momentum with input ${angle:x2} differs from native edge admission: " +
                        $"state {memory.ReadField("wScreenTransitionState")}/{native[0xcd04]}, position {player.PrecisePosition}/{expected}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDiveJumpCollisionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool reenterWater in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(4, 0x80);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var inventory = session.Inventory;
                var room = rooms.CurrentRoom;
                world.Clear();
                inventory.GiveTreasure(TreasureId.Flippers, 0);
                inventory.GiveTreasure(TreasureId.Feather, 1);
                inventory.EquipA(TreasureId.Feather); inventory.EquipB(TreasureId.None);
                var point = new Vector2(80, 88);
                var types = TilePropertyDatabase.For(rooms.AssetRoot);
                byte water = (byte)Enumerable.Range(0, 256).First(tile =>
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Water &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.Water);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                void SetSurface(byte tile, byte collision)
                {
                    for (int y = 0; y < room.HeightInTiles; y++)
                    for (int x = 0; x < room.WidthInTiles; x++)
                        room.SetPositionTileAndCollision(new Vector2(x * 16 + 8, y * 16 + 8), tile, collision, 0);
                }
                SetSurface(water, 0x10);
                player.WarpTo(point); player.Face(Vector2I.Up);
                var native = new BraceletRom(room, point, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation(); native[0xd004] = 1; native[0xd009] = 0xff;
                native[0xd024] = 0x80; native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root);
                int update = 0;
                int previous = 0;
                bool knownVisibilityEstablished = false;
                void Step(int keys = 0)
                {
                    int edge = keys & ~previous; previous = keys;
                    app.Step(1, (keys & 0x40) != 0 ? Vector2.Up : Vector2.Zero, MenuRomActions(keys), MenuRomActions(edge), batched: batched,
                        afterUpdate: () =>
                        {
                            native.UpdateLinkItems(++update, keys);
                            bool enabled = (native[0xd024] & 0x80) != 0;
                            if (player.TopDownSwimming && !player.TopDownAirborne)
                            {
                                var collisionSlot = TasObjectSlots.CaptureSlot(session, player, true, "special", 0);
                                FailIf(!player.NativeLinkCollisionTypePublished || collisionSlot.fields["collision_type"] is not int collisionType ||
                                    collisionType != native[0xd024], $"{game}: native surface/diving collision type differs at update {update}.");
                                if (player.TopDownSwimmingState is 2 or 3)
                                {
                                    FailIf(collisionSlot.fields["var35"] is not int stroke || stroke != native[0xd035] ||
                                        session.Rooms.RuntimeState.ReadWramByte(0xd035) != native[0xd035],
                                        $"{game}: native flipper-stroke handler differs at update {update}.");
                                    foreach (var (field, offset) in new[] { ("speed_tmp", 0x11), ("var12", 0x12), ("var13", 0x13) })
                                        FailIf(collisionSlot.fields[field] is not int observed || observed != native[0xd000 + offset],
                                            $"{game}: native swim convergence {field} differs at update {update}.");
                                }
                                if (player.NativeSwimmingCounter2 is int diveCounter)
                                    FailIf(collisionSlot.fields["counter2"] is not int timer2 ||
                                        timer2 != diveCounter || timer2 != native[0xd007],
                                        $"{game}: native dive countdown differs at update {update}.");
                                if (player.TopDownSwimmingState == 2 || player.TopDownSwimBurstState != 0)
                                    FailIf(collisionSlot.fields["counter1"] is not int timer || timer != native[0xd006],
                                        $"{game}: native active flipper/entry countdown differs at update {update}.");
                            }
                            if (player.TopDownSwimmingState == 3 && !player.TopDownAirborne || player.TopDownAirborne ||
                                knownVisibilityEstablished && player.TopDownSwimmingState == 2)
                            {
                                FailIf(!player.NativeLinkVisibilityPublished || rooms.RuntimeState.ReadWramByte(0xd01a) != native[0xd01a],
                                    $"{game}: swimming/diving/air visibility byte differs at update {update}.");
                                knownVisibilityEstablished = true;
                            }
                            if (player.TopDownAirborne && native[0xd004] == 1)
                            {
                                FailIf(player.NativeDispatchSpeedZ(1) != unchecked((short)native.Word(0xd014)),
                                    $"{game}: normal airborne speedZ differs during dive-to-Feather update {update}.");
                                var capture = TasObjectSlots.CaptureSlot(session, player, true, "special", 0);
                                FailIf(!player.NativeLinkCollisionTypePublished ||
                                    !capture.fields.TryGetValue("collision_type", out var collision) ||
                                    Convert.ToInt32(collision) != native[0xd024],
                                    $"{game}: native airborne collision byte differs during dive-to-Feather update {update}.");
                                FailIf(capture.fields["speed_z"] is not int speedZ || speedZ != unchecked((short)native.Word(0xd014)),
                                    $"{game}: TAS normal airborne speedZ differs at update {update}.");
                            }
                            int z = unchecked((short)native.Word(0xd00e));
                            if (player.TopDownSwimming && player.NativeNormalMotionPublished)
                                FailIf(!player.NativeWallProbePublished || rooms.RuntimeState.ReadWramByte(0xd033) != native[0xd033],
                                    $"{game}: swimming wall register differs at update {update}.");
                            FailIf(player.PatchCollisionsEnabled != enabled || player.ObjectZFixed != z ||
                                player.PrecisePosition != new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256,
                                $"{game}, dive-to-jump update {update}: contact {player.PatchCollisionsEnabled}/{enabled}, Z {player.ObjectZFixed}/{z}, position {player.PrecisePosition}/{native.Word(0xd00c)/256f},{native.Word(0xd00a)/256f}.");
                        });
                }
                for (int i = 0; i < 12; i++) Step();
                Step(2);
                FailIf(!player.TopDownDiving || player.PatchCollisionsEnabled ||
                    player.NativeSwimmingCounter2 != 0x78 || native[0xd007] != 0x78,
                    $"{game}: native diving must initialize counter2 and disable Link body contact.");
                if (reenterWater)
                {
                    // Leave a nonzero var12 in the preceding swimming owner.
                    for (int i = 0; i < 4 && native[0xd012] == 0; i++) Step(0x40);
                    FailIf(native[0xd012] == 0, $"{game}: dive fixture did not establish a convergence phase.");
                }
                // Stage the same water-to-ground tile boundary for both
                // implementations; launch Feather on the very first land visit.
                SetSurface(floor, 0); native.CopyRoom(room);
                Step(reenterWater ? 0x41 : 1);
                FailIf(!player.TopDownAirborne || player.PatchCollisionsEnabled,
                    $"{game}: the direct jump must retain the disabled collision bit.");
                if (reenterWater) { SetSurface(water, 0x10); native.CopyRoom(room); }
                for (int i = 0; i < 40 && player.TopDownAirborne; i++) Step(reenterWater ? 0x40 : 0);
                FailIf(player.TopDownAirborne || !player.PatchCollisionsEnabled,
                    $"{game}: the native landing restores collision admission.");
                if (reenterWater)
                {
                    FailIf(!player.TopDownSwimming || native[0xd012] != 0,
                        $"{game}: airborne handler must clear the shared convergence counter before swimming.");
                    for (int i = 0; i < 12 && player.TopDownSwimmingEntryCounter > 1; i++) Step(0x40);
                    Step(0x41); // A burst on the final locked swimming visit.
                    for (int i = 0; i < 12; i++) Step(0x40);
                }
                // Same-room exit/landing retains the live counter. Both full
                // object bank clear and cutscene Link slot clear erase it.
                var clear = new LinkCollisionRom(bankedStack: true, game: game);
                clear[0xd007] = native[0xd007];
                FailIf(clear[0xd007] == 0 || player.TopDownDiveCounter != clear[0xd007],
                    $"{game}: a real dive countdown must survive the earlier swim exit.");
                if (reenterWater)
                {
                    clear.Call(game == OracleGame.Ages ? 0x35ba : 0x353c, bank: 0);
                    player.ClearLinkObjectForCutscene();
                }
                else
                {
                    clear.Call(game == OracleGame.Ages ? 0x3597 : 0x3519, bank: 0);
                    player.ClearNativeLinkRegistersForRoomLoad();
                }
                FailIf(clear[0xd007] != 0 || player.TopDownDiveCounter != clear[0xd007] ||
                    player.NativeSwimmingCounter2 is not null,
                    $"{game}: native object clear must erase the live dive countdown and its publication.");
            });
    }
    [Godot.IgnoreMember]
    private void ValidateSharedDiveItemGetRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool dive in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(4, 0x80);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                session.Entities.Clear();
                session.Inventory.GiveTreasure(TreasureId.Flippers, 0);
                session.Inventory.EquipA(0); session.Inventory.EquipB(0);
                var types = TilePropertyDatabase.For(rooms.AssetRoot);
                byte water = (byte)Enumerable.Range(0, 256).First(tile =>
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Water &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.Water);
                for (int y = 0; y < room.HeightInTiles; y++)
                for (int x = 0; x < room.WidthInTiles; x++)
                    room.SetPositionTileAndCollision(new Vector2(x * 16 + 8, y * 16 + 8), water, 0x10, 0);
                Vector2 point = new(80, 88); player.WarpTo(point); player.Face(Vector2I.Up);
                var native = new BraceletRom(room, point, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData); native.InitializeWalkingAnimation(); native[0xd004] = 1;
                native[0xd009] = 0xff; native[0xd024] = 0x80; native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root); int update = 0, previous = 0;
                void Step(int keys = 0)
                {
                    int edge = keys & ~previous; previous = keys;
                    app.Step(1, Vector2.Zero, MenuRomActions(keys), MenuRomActions(edge), batched: batched,
                        afterUpdate: () => native.UpdateLinkItems(++update, keys));
                }
                for (int i = 0; i < 12; i++) Step();
                if (dive) Step(2);
                byte mode = dive ? (byte)0x0c : (byte)0x0b;
                FailIf(!player.TopDownSwimming || player.TopDownDiving != dive || native[0xd030] != mode,
                    $"{game}: native swim/dive item-get fixture must begin in mode {mode:x2}.");
                FailIf(player.NativeDispatchAngle(1) != native[0xd009] || player.NativeDispatchSpeed(1) != native[0xd010],
                    $"{game}: item-get must start with matching live swim motion registers.");
                player.RequestGetItemState(0x80); native.RequestGetItemState(0x80);
                bool itemPose = false, restored = false;
                for (int i = 0; i < 8 && !restored; i++)
                {
                    Step();
                    int reported = rooms.RuntimeState.ReadWramByte(0xd030);
                    int state = native[0xd004];
                    FailIf(player.NativeDispatchAngle(state) != native[0xd009] || player.NativeDispatchSpeed(state) != native[0xd010],
                        $"{game}: item-get must retain the actual swim movement owner through state {state:x2}.");
                    FailIf(reported != native[0xd030] || rooms.RuntimeState.ReadWramByte(0xd020) != native[0xd020],
                        $"{game}: item-get while swimming must select and restore the original mode/counter.");
                    if (native[0xd030] == 0x0e) itemPose = true;
                    if (itemPose && native[0xd004] == 1 && native[0xd030] == mode)
                    {
                        restored = true;
                        FailIf(player.TopDownSwimAnimationFrame < 0 || !player.TopDownSwimming,
                            $"{game}: restored swim body must use its live native animation cursor.");
                    }
                }
                FailIf(!itemPose || !restored, $"{game}: native item-get must finish and restore swimming/diving without a scripted pose.");
            });
    }

}
