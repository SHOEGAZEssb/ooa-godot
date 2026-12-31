namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateWaterfallWarpsRom()
    {
        CheckSeasonsWaterfallTable();
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CompareWaterfallOnFoot(root, game, batched));
        foreach (var (subId, start) in new (int, Vector2)[] {
            (2, new(32, 108)), (3, new(88, 121)), (4, new(72, 92)) })
            WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
                CompareWaterfallRide(root, batched, subId, start));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CompareWaterfallRide(root, batched, 3, new(88, 121), masterDiver: true));
    }

    private static void CheckSeasonsWaterfallTable()
    {
        const string path = "validation://waterfall_warps.tsv";
        const string rows = "# subid\tdest-group\tdest-room\tposition\tradius-y\tradius-x\tsource\n" +
            "02\t05\tbc\t97\t10\t16\tfixture\n03\t05\tbd\t97\t10\t24\tfixture\n04\t05\t0d\t97\t10\t24\tfixture\n" +
            "05\t00\t2e\t61\t10\t0\tfixture\n06\t00\t2e\t75\t10\t0\tfixture\n";
        static void Parse(string data) => SeasonsWaterfallRoutes.Parse(
            GeneratedTable.ParseForValidation(path, data, SeasonsWaterfallRoutes.Schema));

        // A bad final route must fail while loading, even if no room requests it.
        const string last = "07\t00\t5a\t54\t10\t0\tfixture";
        Parse(rows + last);
        ExpectGeneratedTableFailure(() => Parse(rows), path, "$1f:$07");
        foreach (var (column, bad) in new[] { (0, "08"), (1, "05"), (2, "100"), (3, "80"),
                     (4, "256"), (5, "-1"), (5, "1"), (6, "") })
        {
            string[] fields = last.Split('\t');
            fields[column] = bad;
            ExpectGeneratedTableFailure(() => Parse(rows + string.Join('\t', fields)),
                $"{path}:7:", SeasonsWaterfallRoutes.Schema.Columns[column]);
        }
        ExpectGeneratedTableFailure(() => Parse(rows.Replace("\t16\t", "\t256\t") + last), $"{path}:2:", "radius-x");
    }

    private static void CompareWaterfallOnFoot(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        bool ages = game == OracleGame.Ages;
        var session = root._gameplaySession!;
        var app = new ApplicationValidationFixture(root);
        var link = root._scene.Player;
        var rooms = session.Rooms;
        link.Inventory.AssignAnimalCompanion(0x0c);
        link.Inventory.GiveTreasure(TreasureId.Flippers, 0);
        if (ages) rooms.SaveData.WriteWramByte(0xc649, 8);
        int room = ages ? 0x37 : 0x2e, y = ages ? 24 : 88;
        foreach (int x in new[] { 10, 54 })
        {
            if (ages) root.LoadDebugRoom(0, room);
            else root._seasonsGameplay!.LoadRoom(room, 0);
            Vector2 start = new(x, y);
            link.WarpTo(start);
            var rom = new BraceletRom(rooms.CurrentRoom, start, 2, 0xff, game: game);
            rom.LoadSave(rooms.SaveData);
            rom[0xcd00] = 1;
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, room));
            int slot = ages ? 0xd340 : 0xd240, tick = 0;
            app.Step(3, Vector2.Left, batched: batched, afterUpdate: () =>
            {
                rom.UpdateLinkItems(++tick, 0x20, interactions: true);
                int state = ages ? session.Entities.Entities<WaterfallWarpRoomEntity>().Single().State :
                    rooms.RuntimeState.ReadWramByte(slot + 4);
                if (ages)
                {
                    var physical = TasObjectSlots.Capture(session, link, true).Slots["interaction"][(slot-0xd040)/256];
                    foreach (var (field, offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4),
                        ("collision_radius_y",0x26), ("collision_radius_x",0x27) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[slot+offset],
                            $"Ages waterfall native {field} differs at visit {tick}.");
                }
                FailIf(rom[slot + 1] != 0x1f || state != rom[slot + 4] || session.Transitions.IsTransitioning ||
                    rom.ReadNativeByte(ages ? 0xcc4b : 0xcc67) != 0 ||
                    !ages && rooms.RuntimeState.ReadField("wDisableWarpTiles") != rom.ReadNativeByte(0xccaa),
                    $"{game} waterfall on foot X={x}, update {tick}, state {state}/{rom[slot+4]}, " +
                    $"tiles {rooms.RuntimeState.ReadField("wDisableWarpTiles")}/{rom.ReadNativeByte(0xccaa)}.");
            });
        }
        if (ages)
        {
            // The original restricted interaction pass admits a cold
            // waterfall entrance during the first scroll visit, then freezes
            // state 2 until ordinary updates resume.
            root.LoadDebugRoom(0, room);
            Vector2 start = new(54, y);
            link.WarpTo(start);
            var native = new BraceletRom(rooms.CurrentRoom, start, 2, 0xff);
            native.LoadSave(rooms.SaveData);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, room));
            native[0xcd00] = 8;
            rooms.RuntimeState.SetField("wScrollMode", 8);
            var entrance = session.Entities.Entities<WaterfallWarpRoomEntity>().Single();
            for (int visit = 1; visit <= 2; visit++)
            {
                session.Entities.DispatchScrollingObjects(link);
                native.AdvanceInteractions(visit);
                var captured = TasObjectSlots.Capture(session, link, true).Slots["interaction"][3];
                foreach (var (field, offset) in new (string, int)[] {
                    ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4),
                    ("collision_radius_y", 0x26), ("collision_radius_x", 0x27) })
                    FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd340+offset],
                        $"Ages waterfall scroll visit {visit}: {field} differs from native {native[0xd340+offset]}.");
                FailIf(entrance.State != 2, $"Ages waterfall scroll visit {visit} didn't retain armed state.");
            }
            rooms.RuntimeState.SetField("wScrollMode", 1);
            CompareAgesWaterfallCurrent(root);
        }
    }

    private static void CompareAgesWaterfallCurrent(FrontendValidationRoot root)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        // Ages fixture for dimitriAddWaterfallResistance. Put a waterfall at
        // the south edge of $0:$27 and let the current carry an idle mount.
        root.LoadDebugRoom(0, 0x27);
        Vector2 edge = new(88, 121);
        rooms.CurrentRoom.SetPositionTileAndCollision(edge, 0xff, 0, 0);
        link.WarpTo(edge);
        session.Entities.Spawn(new DimitriCompanionSpawn(edge, 2, 0, 0x27, Riding: true));
        CompanionRuntimeState.BeginAnimalRide(rooms.RuntimeState, rooms.SaveData, 0x0c, edge, 2);
        var rider = new BraceletRom(rooms.CurrentRoom, edge, 2, 0xff);
        rider.LoadSave(rooms.SaveData);
        rider[0xcc2c] = 0xd1; rider[0xd001] = 9;
        rider[0xd100] = 3; rider[0xd101] = 0x0c; rider[0xd104] = 5;
        rider[0xd108] = 2; rider[0xd109] = 0xff; rider[0xd10b] = 121; rider[0xd10d] = 88;
        rider[0xd13c] = 0xff; rider[0xcd00] = 1; rider[0xcd0c] = 154; rider[0xcd0d] = 121;
        for (int tick = 1; tick <= 2; tick++)
        {
            app.Step(1, Vector2.Zero);
            rider.UpdateLinkItems(tick, 0);
            rider.AdvanceScreenBoundary();
            FailIf(session.Transitions.ScrollActive != (rider[0xcd00] == 4) ||
                CompanionRuntimeState.Read(rooms.RuntimeState).YFixed != rider.Word(0xd10a) ||
                tick == 1 && rooms.RuntimeState.ReadField("wDisableWarpTiles") != rider[0xcc90],
                $"Ages waterfall fixture update {tick} Y {CompanionRuntimeState.Read(rooms.RuntimeState).YFixed}/{rider.Word(0xd10a)}, scroll {session.Transitions.ScrollActive}/{rider[0xcd00]}.");
        }
        FailIf(!session.Transitions.ScrollActive || rooms.CurrentRoom.Id != 0x37, "Ages waterfall did not force a south scroll.");
    }

    private static void CompareWaterfallRide(FrontendValidationRoot root, bool batched, int subId, Vector2 start,
        bool masterDiver = false)
    {
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var memory = s.Memory;
        int room = subId == 4 ? 0x5a : 0x2e, season = subId == 4 ? 2 : 0;
        // stage a retained riding body, including Dimitri's state 1 collision radii.
        s.Inventory.AssignAnimalCompanion(0x0c);
        if (masterDiver) s.Inventory.GiveTreasure(TreasureId.Essence, 2); // master diver can appear in the middle cave
        var linkStart = start + new Vector2(0x10 / 256f, 0x8c / 256f);
        s.Link.WarpTo(linkStart);
        CompanionRuntimeState.BeginAnimalRide(memory, s.Save, 0x0c, start, 0);
        memory.SetWramByte(0xd110, 0x28);
        memory.SetWramByte(0xd11a, 0x81);
        memory.SetWramByte(0xd126, 6);
        memory.SetWramByte(0xd127, 6);
        s.LoadRoom(room, season);
        // A retained mounted Link comes from companionFinalizeMounting with
        // the completed jump cursor, not the debug placement's walking cursor.
        LinkNativeAnimationDatabase.For(s.Rooms.AssetRoot).Set(memory, 0x18);
        memory.SetWramByte(0xd020, 0x7c);
        var sounds = s.Sound.AttachPlayRequestAudit();
        var rom = new BraceletRom(s.Room, start, 0, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom.SetNativeByte(0xcc48, 0xd1);
        rom.SetLinkAnimation(0x18);
        rom[0xd020] = 0x7c;
        rom[0xd001] = 9;
        rom.Word(0xd00c, (int)(linkStart.X * 256));
        rom.Word(0xd00a, (int)(linkStart.Y * 256));
        rom[0xd100] = 3; rom[0xd101] = 0x0c; rom[0xd104] = 5;
        rom[0xd109] = 0xff; rom[0xd10b] = (byte)start.Y; rom[0xd10d] = (byte)start.X;
        rom[0xd110] = 0x28; rom[0xd11a] = 0x81; rom[0xd13c] = 0xff;
        rom[0xd126] = rom[0xd127] = 6;
        rom[0xcd00] = 1; rom[0xcd04] = 2; rom[0xcd0c] = 154; rom[0xcd0d] = 121;
        rom[0xcc32] = (byte)season;
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
        // A matched cold residency table exposes real transfers rather than
        // depending on whatever graphics the previous fixture left resident.
        const int cursor = 0xcc05, headers = cursor + 2;
        s.Entities.ObjectGraphics.ClearResidentHeaders();
        memory.SetWramByte(cursor, 0);
        rom.SetNativeByte(cursor, 0);
        for (int i = 0; i < 16; i++) rom.SetNativeByte(headers + i, 0);
        int update = 0;
        var coldHeaders = new List<byte>();
        HashSet<byte> NativeHeaders() => Enumerable.Range(0, 8)
            .Select(i => rom.ReadNativeByte(headers + 2 * i)).Where(header => header != 0).ToHashSet();
        void AdvanceNativeArrival()
        {
            var resident = NativeHeaders();
            rom.AdvancePaletteThread();
            rom.UpdateLinkItems(++update, 0, interactions: true);
            // The atomic ROM fixture runs with LCD off, so model the native
            // palette thread visits for each cold graphics admission it made.
            foreach (byte loaded in NativeHeaders().Except(resident))
            {
                coldHeaders.Add(loaded);
                rom.AdvancePaletteThread();
            }
        }
        string Context() => $"Seasons $1f:${subId:x2} update {update} batched={batched}";
        void CompareSlot(int slot)
        {
            foreach (int offset in new[] { 0, 1, 2, 4, 0x0b, 0x0d, 0x26, 0x27, 0x30, 0x31, 0x32 })
                FailIf(memory.ReadWramByte(slot + offset) != rom[slot + offset],
                    $"{Context()} ${slot+offset:x4} = ${memory.ReadWramByte(slot+offset):x2}/ROM ${rom[slot+offset]:x2}.");
        }
        void CompareBody()
        {
            var pos = CompanionRuntimeState.Read(memory).Position;
            FailIf(pos.X * 256 != rom.Word(0xd10c) || pos.Y * 256 != rom.Word(0xd10a) ||
                memory.ReadField("wLinkObjectIndex") != rom.ReadNativeByte(0xcc48) ||
                s.Save.LastAnimalMountY != rom[0xc638] || s.Save.LastAnimalMountX != rom[0xc639],
                $"{Context()} Dimitri {pos}/ROM ({rom.Word(0xd10c)/256f},{rom.Word(0xd10a)/256f}); " +
                $"fade {s.Transitions.PhaseName}/{rom.ReadNativeByte(0xc4ab):x2}:{rom.ReadNativeByte(0xc4ad):x2}, " +
                $"scroll {memory.ReadField("wScrollMode"):x2}/{rom[0xcd00]:x2}, " +
                $"extra {string.Join(",", coldHeaders.Select(h => h.ToString("x2")))}; " +
                $"native gfx {string.Join(",", Enumerable.Range(0, 8).Select(i => rom.ReadNativeByte(headers + 2 * i).ToString("x2")))}; " +
                $"clone gfx {string.Join(",", Enumerable.Range(0, 8).Select(i => memory.ReadWramByte(headers + 2 * i).ToString("x2")))}.");
        }
        void CompareRetainedLink()
        {
            var nativePosition = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
            FailIf(s.Link.PrecisePosition != nativePosition || !s.Link.CompanionRideActive ||
                memory.ReadWramByte(0xd030) != rom[0xd030] || memory.ReadWramByte(0xd020) != rom[0xd020],
                $"{Context()} mounted fade release: Link {s.Link.PrecisePosition}/{nativePosition}, " +
                $"mode {memory.ReadWramByte(0xd030):x2}/{rom[0xd030]:x2}, counter {memory.ReadWramByte(0xd020)}/{rom[0xd020]}.");
        }
        void Approach()
        {
            for (int i = 0; i < 80 && !s.Transitions.IsTransitioning; i++)
            {
                app.Step(1, Vector2.Up);
                rom.UpdateLinkItems(++update, 0x40, interactions: true);
                CompareBody();
                FailIf(memory.ReadField("wDisableWarpTiles") != rom.ReadNativeByte(0xccaa),
                    $"{Context()} mounted warp tile lock differs after the rider copy.");
                CompareSlot(0xd240);
                if (room == 0x2e) CompareSlot(0xd340);
                FailIf(s.Transitions.IsTransitioning != (rom.ReadNativeByte(0xcc67) == 3),
                    $"{Context()} warp request mismatch.");
            }
            FailIf(!s.Transitions.IsTransitioning, $"{Context()} no waterfall entry at {CompanionRuntimeState.Read(memory).Position}.");
        }
        void Fade()
        {
            foreach (int address in new[] { 0xcc63, 0xcc64, 0xcc65, 0xcc66 })
                FailIf(memory.ReadWramByte(address) != rom.ReadNativeByte(address),
                    $"{Context()} ${address:x4} = ${memory.ReadWramByte(address):x2}/ROM ${rom.ReadNativeByte(address):x2}.");
            rom.ApplyRequestedWarp();
            FailIf(rom.ReadNativeByte(0xc2ef) != 4, $"{Context()} expected cutscene04.");
            app.Step(32, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                update++;
                rom.AdvancePaletteThread();
                rom.UpdateMountedWarp();
                FailIf(s.Rooms.ActiveGroup != rom.ReadNativeByte(0xcc49) || s.RoomId != rom.ReadNativeByte(0xcc4c),
                    $"{Context()} fade {s.Rooms.ActiveGroup}:{s.RoomId:x2}/ROM {rom.ReadNativeByte(0xcc49)}:{rom.ReadNativeByte(0xcc4c):x2}.");
                CompareBody();
            });
            // the atomic fixture has no VBlank thread. Stage LCD off for
            // synchronous graphics uploads by the banner and cave NPCs.
            rom.SetNativeByte(0xff40, 0);
            FailIf(sounds.Requests.Contains(SoundId.SndEnterCave) || rom.Sounds.Contains(SoundId.SndEnterCave),
                $"{Context()} mounted fade must bypass the ordinary cave cue.");
            FailIf(memory.ReadField("wWarpDestPos") != rom.ReadNativeByte(0xcc66),
                $"{Context()} arrival marker ${memory.ReadField("wWarpDestPos"):x2}/ROM ${rom.ReadNativeByte(0xcc66):x2}.");
        }
        Approach();
        Fade();
        long hostStart = app.UpdateCount;
        app.Step(33, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            AdvanceNativeArrival();
            CompareBody();
            CompareSlot(0xd240);
            if (!s.Transitions.IsTransitioning) CompareRetainedLink();
            FailIf(s.Transitions.IsTransitioning != (rom.ReadNativeByte(0xc4ab) != 0) ||
                s.Sound.NativeActiveMusic != rom.ReadNativeByte(0xcc51),
                $"{Context()} arrival fade {s.Transitions.IsTransitioning}/{rom.ReadNativeByte(0xc4ab)}, music {s.Sound.NativeActiveMusic}/{rom.ReadNativeByte(0xcc51)}.");
        });
        if (masterDiver || subId == 4)
        {
            byte expectedHeader = masterDiver ? (byte)0x32 : (byte)0x33;
            FailIf(!coldHeaders.Contains(expectedHeader) || app.UpdateCount - hostStart != 33 + coldHeaders.Count,
                $"{Context()} cold cave NPC header {expectedHeader:x2} must consume native VBlank continuations.");
            if (masterDiver) return; // the original three route fixtures continue through their return crossings below
        }
        for (int i = 0; i < 48 && !s.Scrolling; i++)
        {
            app.Step(1, Vector2.Down);
            rom.UpdateLinkItems(++update, 0x80, interactions: true);
            rom.AdvanceScreenBoundary();
            CompareBody();
            FailIf(s.Scrolling != (rom[0xcd00] == 4), $"{Context()} scroll {s.Scrolling}/{rom[0xcd00]}.");
        }
        FailIf(!s.Scrolling, $"{Context()} failed to cross the cave boundary.");
        rom.SelectNextActiveRoom();
        rom.BeginScroll();
        // compare the exit after the full scroll dispatch, including any
        // incoming enemy graphics transfer that suspends the object pass.
        app.StepLogicalUpdates(1, Vector2.Zero);
        rom.UpdateLinkItems(++update, 0, interactions: true);
        CompareBody();
        CompareSlot(0xd240);
        FailIf(s.Scrolling || s.RoomId != rom.ReadNativeByte(0xcc4c) || memory.ReadField("wWarpTransition2") != 3 ||
            rom.ReadNativeByte(0xcc67) != 3 || s.DisabledObjects != 0xff || rom.ReadNativeByte(0xcca4) != 0xff ||
            s.Sound.NativeActiveMusic != rom.ReadNativeByte(0xcc51),
            $"{Context()} expected the outgoing exit to interrupt the first scroll update.");
        app.Step(1, Vector2.Zero);
        rom.UpdateLinkItems(++update, 0, interactions: true);
        Fade();
        FailIf(s.RoomId != room || s.Rooms.ActiveGroup != 0, $"{Context()} did not return to the falls.");
        // The forced scroll may be requested one visit earlier when a cold
        // banner transfer advanced the arrival palette. Stop at that native
        // request; the scroll initialization is compared separately below.
        for (int visit = 0; visit < 34 && rom[0xcd00] != 4; visit++)
            app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                AdvanceNativeArrival();
                rom.AdvanceScreenBoundary();
                CompareBody();
                bool forced = rom[0xcd00] == 4;
                FailIf(s.Scrolling != forced || s.Transitions.IsTransitioning != (forced || rom.ReadNativeByte(0xc4ab) != 0),
                    $"{Context()} unexpected return fade or re-entry.");
                if (!forced)
                {
                    if (!s.Transitions.IsTransitioning) CompareRetainedLink();
                    CompareSlot(0xd240);
                    if (room == 0x2e) CompareSlot(0xd340);
                }
            });
        FailIf(!s.Link.CompanionRideActive || s.Scrolling != (subId == 3), $"{Context()} rider lost on return.");
        if (s.Scrolling)
        {
            rom.SelectNextActiveRoom();
            FailIf(s.RoomId != 0x3e || rom[0xcc30] != 0x3e, $"{Context()} expected forced waterfall scroll into $0:$3e.");
            app.Step(1, Vector2.Zero);
            FailIf(!s.Scrolling, $"{Context()} outgoing entrance incorrectly interrupted the next scroll.");
        }
        else Approach();
    }
}
