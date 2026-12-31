namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedCheckpointRevealRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var transitions = session.Transitions;
                var overlay = root._scene.RoomLoadReveal;
                var memory = session.Rooms.RuntimeState;
                var app = new ApplicationValidationFixture(root);
                var link = root._scene.Player;
                var position = link.PrecisePosition;
                var beforeParse = root._random.CaptureState();
                FailIf(beforeParse.PlacementBufferReady,
                    $"{game}: checkpoint construction must not consume room-placement RNG.");
                var native = new BraceletRom(session.Rooms.CurrentRoom, position, 2, 0xff, game: game);
                native[0xcc2d] = (byte)session.Rooms.ActiveGroup;
                var allocation = new FrontendRom(game);
                for(int address=0xc5b0;address<0xcb00;address++) allocation[address]=root._saveData.ReadWramByte(address);
                FailIf(!transitions.NativeRoomLoadPending || !transitions.IsTransitioning ||
                    link.NativeObjectSlotAllocated || link.NativeLinkEnabled != allocation[0xd000] || link.Visible || allocation[0xd000]!=0 || root._scene.StatusStripPresented,
                    $"{game}: no live Link slot or room status strip may exist before native initializeGame.");
                allocation.InitializeSavedGame();
                FailIf(!allocation.InitializationHandoff || allocation[0xd000]!=3,
                    $"{game}: native initializeGame must allocate w1Link before the room object visits.");
                void Step() => app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                void Compare(byte state, byte substate, int columns)
                {
                    FailIf(!overlay.Active || overlay.LoadedColumns != columns || link.PrecisePosition != position ||
                        memory.ReadField("wScreenTransitionState") != state || memory.ReadField("wScreenTransitionState2") != substate ||
                        memory.ReadField("wScrollMode") != 2,
                        $"{game}: checkpoint reveal expected transition {state}/{substate}, {columns} columns, Link at {position}.");
                }
                byte savedCounter = OracleSaveData.CreateStandardGame(game).ReadField("wPlaytimeCounter");
                FailIf(root._saveData.ReadField("wPlaytimeCounter") != savedCounter,
                    $"{game}: checkpoint graph construction incremented native playtime.");
                var clock = new FrontendRom(game);
                clock[0xc622] = savedCounter; // wPlaytimeCounter
                clock[0xff94] = beforeParse.Rng1;
                clock[0xff95] = beforeParse.Rng2;
                clock.AdvanceMainThreadClock();
                clock.ClearCheckpointLiveMemory();
                clock.Call(game == OracleGame.Ages ? 0x3215 : 0x30ed, 0); // generateRandomBuffer in initializeRoom
                Step(); // initializeGame / func_5a60 returns before cutscene00.
                FailIf(memory.ReadField("wWarpDestPos") != allocation[memory.FieldAddress("wWarpDestPos")],
                    $"{game}: native initializeGame's warp exclusion position differs.");
                var afterParse = root._random.CaptureState();
                FailIf(afterParse.Calls != beforeParse.Calls + 256 ||
                    afterParse.Rng1 != clock[0xff94] || afterParse.Rng2 != clock[0xff95] ||
                    !afterParse.PlacementBuffer.SequenceEqual(Enumerable.Range(0, 256).Select(i => clock.BankByte(4, 0xd000 + i))),
                    $"{game}: first native checkpoint tick must generate the room placement buffer once.");
                FailIf(root._saveData.ReadField("wPlaytimeCounter") != clock[0xc622] ||
                    clock[0xc622] != unchecked((byte)(savedCounter + 1)) ||
                    memory.FrameCounter != clock[0xcc00] || clock[0xcc00] != 0,
                    $"{game}: initializeGame must advance saved playtime once then clear the live counter.");
                FailIf(transitions.NativeRoomLoadPending || !link.NativeObjectSlotAllocated || !root._scene.StatusStripPresented ||
                    link.Visible!=((allocation[0xd01a]&0x80)!=0) || link.NativeLinkEnabled != allocation[0xd000], $"{game}: checkpoint initialization must publish the allocated but not yet initialized Link slot.");
                Compare(0, 0, 0);
                clock.AdvanceMainThreadClock();
                Step(); // screenTransitionState0 initializes room bounds.
                FailIf(memory.FrameCounter != clock[0xcc00] || clock[0xcc00] != unchecked((byte)(savedCounter + 2)),
                    $"{game}: first cutscene00 visit must republish the incremented saved byte.");
                native.InitializeWalkingAnimation();
                FailIf(!link.Visible || !link.NativeObjectSlotAllocated, $"{game}: first native state-zero handler must reveal Link.");
                FailIf(memory.ReadWramByte(0xd030) != native[0xd030] || memory.ReadWramByte(0xd031) != native[0xd031] ||
                    memory.ReadWramByte(0xd020) != native[0xd020], $"{game}: first Link animation differs from native standing initialization.");
                Compare(1, 0, 0);
                native.RevealCameraOrigin(); // execute native screenTransitionState1@substate0.
                Step();
                Compare(1, 1, 0);
                native.AdvanceRoomReveal();
                Step();
                Compare(1, 2, 0);
                for (int column = 1; column <= RoomTransitionController.RoomLoadRevealColumnUpdates; column++)
                {
                    native.AdvanceRoomReveal();
                    Step();
                    Compare(1, 2, native.RevealColumnCount);
                    FailIf(native.RevealColumnCount != column, $"{game}: native column sequence at {column}.");
                }
                native.AdvanceRoomReveal();
                Step();
                FailIf(!native.RevealFinished || overlay.Active || transitions.IsTransitioning ||
                    memory.ReadField("wScreenTransitionState") != 2 || memory.ReadField("wScrollMode") != 1 ||
                    memory.ReadField("wInstrumentsDisabledCounter") != 8 || link.PrecisePosition != position,
                    $"{game}: initial room reveal released on the wrong logical visit.");
                var menu = new MenuRom(session.Rooms.SaveData, session.Rooms.CurrentRoom);
                menu.OpenImmediately(3);
                session.Menus.Inventory.OpenSaveImmediatelyForValidation();
                FailIf(root._scene.StatusStripPresented || menu[0xc486] == 0xf0 || menu[0xc48a] < 0x20,
                    $"{game}: saveQuitMenu_state0 replaces the status strip with register state $05.");
                session.Menus.Inventory.CloseImmediatelyForValidation();
                FailIf(!root._scene.StatusStripPresented,
                    $"{game}: leaving the save menu must restore the room status strip.");
            }, waitForReveal: false);
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var link = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var position = link.PrecisePosition;
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                root._saveData.SetLastAnimalMountPoint(0x28, 0x38);
                room.SetPositionTileAndCollision(position, room.GetMetatile(position), 0x0f, 0);
                var native = new BraceletRom(room, position, 2, 0xff, game: game);
                native.LoadSave(root._saveData);
                native[0xd004] = 0;
                native.UpdateLinkItems(session.Entities.FrameCounter, 0);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                FailIf(link.PrecisePosition.X * 256 != native.Word(0xd00c) ||
                    link.PrecisePosition.Y * 256 != native.Word(0xd00a) ||
                    link.PrecisePosition != new Vector2(0x38, 0x28),
                    $"{game}: linkState00 solid-tile checkpoint must copy saved animal-mount coordinates.");

                // A zero mount point can place state01 at the unsigned edge.
                // Native movement underflows its position word before the
                // screen boundary clamps the high byte to the opposite edge.
                var memory = session.Rooms.RuntimeState;
                memory.SetField("wScrollMode", 1);
                var collision = new RoomCollision(() => room, (_, _) => false, memory,
                    _ => true, normalizeCornerWalls: game == OracleGame.Ages);
                foreach (var (start, angle) in new[]
                {
                    (new Vector2(80, 0), 0), (new Vector2(0, 64), 0x18)
                })
                {
                    room.SetPositionTileAndCollision(start, room.GetMetatile(start), 0, 0);
                    var movement = new BraceletRom(room, start, 2, 0xff, game: game);
                    movement.Walk(angle);
                    Vector2 expected = new Vector2(movement.Word(0xd00c), movement.Word(0xd00a)) / 256;
                    Vector2 actual = OracleObjectPosition.FromPixels(start +
                        collision.ResolveNativeMovement(start, 0x28, angle, true)).PrecisePosition;
                    FailIf(actual != expected || (angle == 0 ? actual.Y : actual.X) != 255,
                        $"{game}: native Link movement must wrap $00 to $ff before boundary clamping.");
                }
            }, waitForReveal: false);
    }
}
