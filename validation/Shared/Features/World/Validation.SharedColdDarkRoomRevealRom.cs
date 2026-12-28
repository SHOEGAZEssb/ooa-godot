namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedDarkRoomMenuReturnRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(5, 0xa8);
                else root._seasonsGameplay!.DebugTravel(4, 0x6a);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var menus = session.Menus;
                var transition = session.Transitions;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                player.WarpTo(new(72, 72));
                room.SetTemporaryBackgroundPaletteOffset(-16);
                app.Step(1, Vector2.Zero, MenuRomActions(8), MenuRomActions(8), batched);
                for (int visit = 0; visit < 40 && menus.Lifecycle.CurrentPhase != Phase.Open; visit++)
                    app.Step(1, Vector2.Zero, batched: batched);
                FailIf(menus.Lifecycle.CurrentPhase != Phase.Open, $"{game}: native dark-room menu must open.");
                var native = new MenuRom(rooms.SaveData, room);
                native[memory.FieldAddress("wDungeonIndex")] = (byte)rooms.CurrentDungeonIndex;
                native.OpenImmediately(1);
                int opened = memory.FieldAddress("wOpenedMenuType"), mode = memory.FieldAddress("wPaletteThread_mode");
                native[memory.FieldAddress("wPaletteThread_parameter")] = 0xf0;
                var position = player.PrecisePosition;
                int dark = 0;
                for (int visit = 0; visit < 60; visit++)
                {
                    int keys = visit == 0 ? 8 : 0;
                    native.Update(keys, keys, visit);
                    bool paused = native[opened] != 0;
                    bool alreadyDarkening = native[mode] == 5;
                    native.AdvancePalette();
                    app.Step(1, Vector2.Zero, MenuRomActions(keys), MenuRomActions(keys), batched);
                    FailIf(menus.Lifecycle.IsActive != paused || paused && player.PrecisePosition != position,
                        $"{game}: dark menu close diverged at {visit}: clone {menus.Lifecycle.CurrentPhase}, ROM menu {native[opened]} palette {native[mode]}.");
                    if (native[mode] == 5)
                    {
                        dark++;
                        // Native transitions from mode 7 to 5 in the palette
                        // thread after this menu visit. Compare every subsequent
                        // palette step at the next menu admission boundary.
                        if (alreadyDarkening)
                            FailIf(transition.NativePaletteThreadMode != 5 || room.TemporaryBackgroundPaletteOffset != unchecked((sbyte)native[0xc2ff]),
                                $"{game}: dark menu palette diverged at {visit}: clone {transition.NativePaletteThreadMode}/{room.TemporaryBackgroundPaletteOffset}, ROM {native[mode]}/{unchecked((sbyte)native[0xc2ff])}.");
                    }
                    if (!paused)
                    {
                        FailIf(dark != 17 || room.TemporaryBackgroundPaletteOffset != -16 || transition.NativePaletteFadeActive,
                            $"{game}: room fade must complete through original 17 mode-five boundaries; observed {dark}.");
                        return;
                    }
                }
                throw new InvalidOperationException($"{game}: native dark menu failed to release gameplay.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDarkRoomWarpFadeRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, roomId = ages ? 0xa8 : 0x6d;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var transition = session.Transitions;
                var link = root._scene.Player;
                var memory = rooms.RuntimeState;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                var source = rooms.CurrentRoom;
                var spawn = Enumerable.Range(2, source.HeightInTiles - 4)
                    .SelectMany(y => Enumerable.Range(2, source.WidthInTiles - 4).Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
                    .First(point => source.GetTerrainInfo(point) is { Collision: 0, Hazard: HazardType.None } &&
                        source.GetTerrainInfo(point + Vector2.Right * 8) is { Collision: 0, Hazard: HazardType.None });
                int packed = source.GetPackedPosition(spawn);
                int dungeon = rooms.CurrentDungeonIndex;
                FailIf(dungeon < 0, $"{game}: dark arrival fixture must use a real dungeon room.");
                transition.ApplyWarpWithFadeOut(link, new Warp(group, roomId, packed, 0,
                    WarpSourceTransition.FadeOut, group, roomId, packed, 0, WarpDestinationTransition.Basic));
                app.Step((int)RoomTransitionController.WarpFadeFrames, Vector2.Zero, batched: batched);
                FailIf(!transition.IsTransitioning || transition.PhaseName != "FadeIn",
                    $"{game}: ordinary full-room load must begin its white arrival fade, got {transition.PhaseName}.");
                var room = rooms.CurrentRoom;
                var position = link.PrecisePosition;
                var handler = session.Entities.EntityAdapters<DarkRoomHandlerRoomEntity>().Single();
                // The native reference exercises the palette and dark-room
                // handler only. Other cold object graphics have independent
                // continuation coverage and must not add fixture VBlanks.
                foreach (var actor in session.Entities.EntityAdapters<IRoomEntity>().Where(actor => actor != handler).ToArray())
                    session.Entities.RetireEntity(actor);
                var native = new BraceletRom(room, position, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)group);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)roomId);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"), (byte)dungeon);
                native.BeginRoomWhiteFade();
                int mode = memory.FieldAddress("wPaletteThread_mode"), parameter = memory.FieldAddress("wPaletteThread_parameter");
                FailIf(native.ReadNativeByte(mode) != 7 || native.ReadNativeByte(parameter) != 0xf0,
                    $"{game}: native room properties must arm full darkening behind the white fade.");
                int darkVisits = 0;
                for (int visit = 1; visit <= 60; visit++)
                {
                    native.AdvancePaletteThread();
                    app.StepHostUpdates(1, Vector2.Right, batched: batched);
                    int nativeMode = native.ReadNativeByte(mode);
                    if (nativeMode == 5)
                    {
                        darkVisits++;
                        FailIf(!transition.ArrivalOwnsRoomDarkening || transition.NativePaletteThreadMode != 5 ||
                            room.TemporaryBackgroundPaletteOffset != unchecked((sbyte)native.ReadNativeByte(0xc2ff)),
                            $"{game}: mode-seven handoff differs on visit {visit}: clone {transition.PhaseName}/{transition.NativePaletteThreadMode}/offset {room.TemporaryBackgroundPaletteOffset}, ROM mode {nativeMode}/offset {native.ReadNativeByte(0xc2ff):x2}.");
                    }
                    if (nativeMode != 0)
                        FailIf(!transition.IsTransitioning || !transition.PaletteFadeActive || link.PrecisePosition != position || handler.Initialized,
                            $"{game}: dark arrival admitted Link movement or torch scanning before visit {visit}.");
                    else
                    {
                        FailIf(darkVisits == 0 || transition.IsTransitioning || transition.PaletteFadeActive ||
                            room.TemporaryBackgroundPaletteOffset != -16 || !handler.Initialized,
                            $"{game}: ordinary dark room warp must finish precisely with native mode five.");
                        return;
                    }
                }
                throw new InvalidOperationException($"{game}: dark warp palette did not finish.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedColdDarkRoomRevealRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, roomId = ages ? 0xa8 : 0x39;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var transitions = session.Transitions;
                var room = rooms.CurrentRoom;
                var link = root._scene.Player;
                var overlay = root._scene.RoomLoadReveal;
                var app = new ApplicationValidationFixture(root);
                int dungeon = rooms.CurrentDungeonIndex;
                FailIf(dungeon < 0, $"{game}: native dark room fixture must belong to a dungeon.");
                // Initialize the original screenTransitionState0 with the
                // actual room/dungeon IDs. No threshold or wait is injected.
                var native = new ScrollRom(true, 0, (int)(link.PrecisePosition.X * 256),
                    (int)(link.PrecisePosition.Y * 256), game: game);
                native[ages ? 0xcc2d : 0xcc49] = (byte)group;
                native[ages ? 0xcc30 : 0xcc4c] = (byte)roomId;
                native[ages ? 0xcc39 : 0xcc55] = (byte)dungeon;
                native[0xcd00] = 2;
                native[0xcd04] = 0;
                native[0xcd05] = 0;
                native[0xcd06] = 0;
                native.SeedDungeonPalette(0);
                transitions.BeginCheckpointRoomLoad();
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!overlay.Active, $"{game}: checkpoint load did not begin its column reveal.");
                int nativeFadeVisits = 0;
                for (int visit = 1; visit <= 80; visit++)
                {
                    native.Update();
                    native.AdvancePaletteThread();
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    if (native[0xc4ab] != 0) nativeFadeVisits++;
                    FailIf(transitions.NativePaletteThreadMode != native[0xc4ab] ||
                        (room.TemporaryBackgroundPaletteOffset ?? 0) != native.DungeonPaletteOffset,
                        $"{game}: cold dark room update {visit}: palette {transitions.NativePaletteThreadMode}/{native[0xc4ab]}, offset {room.TemporaryBackgroundPaletteOffset}/{native.DungeonPaletteOffset}.");
                    if (native[0xc4ab] != 0)
                        FailIf(!overlay.Active || overlay.LoadedColumns != 0 || !transitions.IsTransitioning,
                            $"{game}: revealed columns or released Link while the ROM palette thread was busy.");
                    if (native[0xcd04] == 2)
                    {
                        FailIf(nativeFadeVisits == 0 || overlay.Active || transitions.IsTransitioning,
                            $"{game}: cold dark room reveal finished on a different native update {visit}.");
                        return;
                    }
                }
                throw new InvalidOperationException($"{game}: cold dark room reveal did not finish.");
            });
    }
}
