namespace Oracles;

public sealed partial class ValidationRoot
{
    // Stage real dungeon source/destination rooms, then use the native
    // palette and Link handlers independently of the clone's transition.
    [Godot.IgnoreMember]
    private void ValidateSharedDungeonHoleArrivalRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool withEnemy in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool seasons = game == OracleGame.Seasons;
                if (seasons) root._seasonsGameplay!.DebugTravel(4, 0x4f);
                else root.LoadDebugRoom(4, 0x34);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var transitions = session.Transitions;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                int packed = seasons ? 0x5c : 0x44;
                link.WarpTo(PackedPosition(packed));
                var source = rooms.CurrentRoom;
                int destination = rooms.DungeonMaps.DungeonHoleDestination(rooms.CurrentDungeonIndex, source.Id).Room;

                transitions.ApplyDungeonHoleWarp(link, packed);
                FailIf(!transitions.BeginRequestedNativeWarp(link), $"{game}: a floor descent must use the post-object Link request.");
                var palette = new BraceletRom(source, link.PrecisePosition, 0, 0xff, game: game);
                palette.SetNativeByte(0xc4ab, 1);
                palette.SetNativeByte(0xc4ac, 1);
                palette.SetNativeByte(0xc2ff, 1);
                for (int visit = 0; palette.ReadNativeByte(0xc4ab) != 0 && visit < 60; visit++)
                {
                    palette.AdvancePaletteThread();
                    app.Step(1, Vector2.Zero, batched: batched);
                    FailIf(rooms.CurrentRoom.Id != source.Id, $"{game}: source room changed on native fade visit {visit + 2}.");
                }
                FailIf(palette.ReadNativeByte(0xc4ab) != 0, $"{game}: native whiteout did not finish.");
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(rooms.CurrentRoom.Id != destination || link.Visible,
                    $"{game}: first cutscene03 room load must stage a hidden Link at the packed destination.");

                if (withEnemy)
                {
                    ValidateFallingArrivalEnemyPalette(game, session, link, app, batched);
                    return;
                }

                // Room load clears native Link and camera ownership; the
                // next warpTransition5 visit initializes the actual fall.
                var arrival = new BraceletRom(rooms.CurrentRoom, link.PrecisePosition, 0, 0xff, game: game);
                arrival.LoadSave(rooms.SaveData);
                arrival.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                int screenY = (int)transitions.WorldToGameplayScreen(Vector2.Zero).Y;
                arrival.SetNativeByte(seasons ? 0xffa8 : 0xffaa, unchecked((byte)-screenY));
                arrival.InitializeWarpDestinationFromStateZero();
                app.Step(1, Vector2.Zero, batched: batched);
                for (int visit = 0; visit < (seasons ? 24 : 80); visit++)
                {
                    FailIf(link.PrecisePosition != new Vector2(arrival.Word(0xd00c), arrival.Word(0xd00a)) / 256 ||
                        link.ObjectZFixed != unchecked((short)arrival.Word(0xd00e)) ||
                        link.FacingVector != Vector2I.Down || rooms.RuntimeState.ReadWramByte(0xd030) != arrival[0xd030] ||
                        link.LinkAnimationCounter != arrival[0xd020],
                        $"{game}: warpTransition5 visit {visit + 1} clone {link.PrecisePosition}/{link.ObjectZFixed}, native {arrival.Word(0xd00c):x4}/{arrival.Word(0xd00a):x4}/{arrival.Word(0xd00e):x4}, animation {rooms.RuntimeState.ReadWramByte(0xd030):x2}/{arrival[0xd030]:x2}.");
                    if (arrival[0xd004] == Player.WarpingState)
                    {
                        var physical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                        foreach (var (field, offset) in new (string, int)[]
                        {
                            ("visible_flags", 0x1a), ("oam_flags_backup", 0x1b), ("oam_flags", 0x1c),
                            ("collision_type", 0x24), ("collision_radius_y", 0x26), ("collision_radius_x", 0x27)
                        })
                            FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != arrival[0xd000 + offset],
                                $"{game}: native arrival retained {field} {value}/{arrival[0xd000 + offset]:x2} differs.");
                        FailIf(!physical.fields.TryGetValue("substate", out var substate) || Convert.ToInt32(substate) != arrival[0xd005] ||
                            arrival[0xd005] == 1 && (!physical.fields.TryGetValue("speed_z", out var speed) || Convert.ToInt32(speed) != unchecked((short)arrival.Word(0xd014))),
                            $"{game}: warpTransition5 visit {visit + 1} live substate/vertical speed differs.");
                        if (arrival[0xd005] == 2)
                            FailIf(!physical.fields.TryGetValue("counter1", out var counter) || Convert.ToInt32(counter) != arrival[0xd006],
                                $"{game}: native arrival collapse countdown differs.");
                    }
                    if (!seasons && arrival[0xd004] == 1)
                    {
                        var physical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                        foreach (var (field, offset) in new (string, int)[]
                        {
                            ("angle", 0x09), ("speed", 0x10), ("var33", 0x33),
                            ("visible_flags", 0x1a), ("collision_type", 0x24)
                        })
                            FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != arrival[0xd000 + offset],
                                $"{game}: native fall's terminal state01 retained {field} {value}/{arrival[0xd000 + offset]:x2} differs.");
                        break;
                    }
                    if (arrival[0xd004] != Player.WarpingState || seasons && arrival[0xd005] != 1) break;
                    arrival.UpdateLinkItems(session.Entities.FrameCounter, 0);
                    app.Step(1, Vector2.Zero, batched: batched);
                }
            });
    }

    private static void ValidateFallingArrivalEnemyPalette(OracleGame game,
        GameplaySession session, Player link, ApplicationValidationFixture app, bool batched)
    {
        // Stage a single common ENEMY_TEKTITE on a real bright dungeon
        // destination. The native palette thread is advanced after each
        // object pass (and once per graphics continuation), independently
        // of the Link fall handler.
        var rooms = session.Rooms;
        var world = session.Entities;
        var room = rooms.CurrentRoom;
        world.Clear();
        var position = Enumerable.Range(1, room.HeightInTiles - 2)
            .SelectMany(y => Enumerable.Range(1, room.WidthInTiles - 2)
                .Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
            .Where(p => !room.IsSolid(p) && room.GetTerrainInfo(p).Hazard == HazardType.None)
            .OrderByDescending(p => p.DistanceSquaredTo(link.PrecisePosition)).First();
        FailIf(!world.TrySpawnEnemy(EnemyId.Tektite, 0, position, "Falling arrival palette fixture", out string error), error);
        var tektite = world.Entities<TektiteCharacter>().Single();
        var seed = world.Random.CaptureState();
        var native = new BraceletRom(room, link.PrecisePosition, ObjectDirection.Up, 0xff, game: game);
        native.LoadSave(rooms.SaveData);
        native.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
        native.SetNativeByte(0xcd00, 1);
        int screenY = (int)session.Transitions.WorldToGameplayScreen(Vector2.Zero).Y;
        native.SetNativeByte(game == OracleGame.Seasons ? 0xffa8 : 0xffaa, unchecked((byte)-screenY));
        native.InitializeWarpArrival(5, 0);
        const int mode = 0xc4ab, offset = 0xc2ff, slot = 0xd080;
        native[mode] = 7; native[0xc4ac] = 1; native[offset] = 31;
        native[slot] = 1; native[slot + 1] = EnemyId.Tektite;
        native.Word(slot + 0x0a, (int)position.Y << 8);
        native.Word(slot + 0x0c, (int)position.X << 8);
        native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
        long rngStart = native.RandomCalls;
        int ordinaryVisits = 0;
        bool sawTerminalPalette = false;
        for (int visit = 0; visit < 70 && ordinaryVisits < 2; visit++)
        {
            if (visit != 0) native.UpdateLinkItems(world.FrameCounter + 1, 0);
            bool paletteActive = native[mode] != 0;
            int counterBefore = native[slot + 6];
            native.AdvanceEnemies(world.FrameCounter + 1);
            long start = app.UpdateCount;
            app.Step(1, Vector2.Zero, batched: batched);
            for (long host = start; host < app.UpdateCount; host++) native.AdvancePaletteThread();
            int? expectedOffset = native[mode] == 7 ? native[offset] : null;
            var random = world.Random.CaptureState();
            FailIf(session.Transitions.NativeArrivalPaletteOffset != expectedOffset ||
                (int)tektite.State != native[slot + 4] || tektite.Counter1 != native[slot + 6] ||
                random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95] ||
                random.Calls - seed.Calls != native.RandomCalls - rngStart,
                $"{game}: falling arrival visit {visit + 1} must sample palette before ENEMY dispatch; " +
                $"counter {tektite.Counter1}/{native[slot + 6]}, palette {session.Transitions.NativeArrivalPaletteOffset}/{expectedOffset}.");
            if (paletteActive && native[mode] == 0)
            {
                sawTerminalPalette = true;
                FailIf(tektite.Counter1 != counterBefore, $"{game}: terminal palette update must not admit initialized enemies.");
            }
            if (!paletteActive) ordinaryVisits++;
        }
        FailIf(!sawTerminalPalette || ordinaryVisits != 2,
            $"{game}: fixture must exercise the terminal palette and two normal enemy visits.");
    }
}
