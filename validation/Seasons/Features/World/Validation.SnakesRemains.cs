namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsExteriorEnemiesRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.WriteField("wKilledGoldenEnemies", 0x05);
            void CheckRoom(int room, int season, bool defeat = false)
            {
                // force a fresh placement even after the golden Moblin dies, so state 0
                // must consult the persistent defeat bit independently of recent kills.
                s.Entities.ClearRecentEnemyDefeats();
                s.LoadRoom(room, season);
                s.Link.WarpTo(new(72, 104));
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.ArrowMoblin);
                native[0xcc32] = (byte)season;
                native.ParseObjectAddress(room == 0x8d ? 0x67be : 0x67c7);
                var rng = s.Entities.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                string where = $"Seasons $0:{room:x2}, season ${season:x2}";
                for (int slot = 0; slot < 16; slot++)
                {
                    int at = 0xd080 + slot * 256;
                    var actor = s.Entities.EnemySlots.At(slot)?.PresentationNode;
                    FailIf((actor is null) != (native[at] == 0), $"{where}: ENEMY slot ${slot:x2} occupancy differs.");
                    if (actor is null) continue;
                    FailIf(actor.Position != new Vector2(native[at + 13], native[at + 11]) ||
                        (actor is ItemDropProducer producer ? native[at + 1] != 0x59 || producer.SubId != native[at + 2] :
                            actor is not ArrowMoblinCharacter moblin || moblin.Record.Id != native[at + 1] || moblin.Record.SubId != native[at + 2]),
                        $"{where}: ENEMY slot ${slot:x2} must match the retail placement.");
                }
                app.StepLogicalUpdates(1, Vector2.Zero);
                native.AdvanceEnemies(s.Entities.FrameCounter);
                int archerSlot = room == 0x8d ? 2 : 0;
                int address = 0xd080 + archerSlot * 256;
                var archer = s.Entities.EnemySlots.At(archerSlot)?.PresentationNode as ArrowMoblinCharacter;
                FailIf((archer is null) != (native[address] == 0) || s.Entities.RoomEnemyCount != native[0xcdd1] ||
                    (archer is not null && (!archer.Visible || archer.Counter != native[address + 6] ||
                        archer.Health != native[address + 0x29] || archer.Record.Palette != (native[address + 0x1b] & 7))),
                    $"{where}: Moblin visibility, stats, route timer or room count differs after initialization.");
                if (!defeat) return;
                archer!.KillFromParent();
                native[address + 0x29] = 0;
                app.StepLogicalUpdates(1, Vector2.Zero);
                native.AdvanceEnemies(s.Entities.FrameCounter);
                FailIf(s.Save.ReadField("wKilledGoldenEnemies") != 0x07 || native[0xc6c9] != 0x07 ||
                    s.Entities.EnemySlots.IsReserved(archerSlot),
                    $"{where}: the Golden Moblin's death must set only bit 1 and free its slot.");
            }
            foreach (int season in new[] { 0, 1, 3, 2 })
            {
                CheckRoom(0x8e, season);
                CheckRoom(0x8d, season, defeat: season == 2);
            }
            CheckRoom(0x8d, 2);
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsBombMerchant()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(0, 0x8d);
            session.Link.WarpTo(new(136, 24));
            for (int tick = 0; tick < 60 && !session.Transitions.IsTransitioning; tick++)
                app.Step(1, Vector2.Zero);
            app.Step(160, Vector2.Zero);
            FailIf(session.Rooms.ActiveGroup != 4 || session.RoomId != 0x33 ||
                !session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x0202,
                $"The $0:8d stair at $18 must enter $4:33 and show TX_0202. Got {session.Rooms.ActiveGroup}:{session.RoomId:x2} at {session.Link.Position}, text {session.Dialogue.SourceTextId:x4}.");
            session.Dialogue.Close();
            app.Step(18, Vector2.Zero);
            var merchant = session.Entities.EntityAdapters<BusinessScrubRoomEntity>().Single();
            FailIf(merchant.Npc.Position != new Vector2(24, 56) || merchant.BushSlot is null ||
                merchant.Data.BushTileFor(4) != 0x20 || merchant.Offer is not { Price: 30, Treasure: TreasureId.Bombs, Parameter: 0x10 },
                "$4:33 must allocate the dungeon bush child for the original ten-bomb offer.");
            session.Link.WarpTo(new(24, 72));
            session.Link.Face(Vector2I.Up);
            app.Step(2, Vector2.Up);
            session.Inventory.GiveTreasure(TreasureId.Bombs, 1);
            session.Save.WriteField("wMaxBombs", 0x10);
            session.Save.WriteField("wNumBombs", 0);
            session.Inventory.AddRupees(29 - session.Inventory.Rupees);
            void Shop(int choice, int result, int wallet, int bombs)
            {
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x450d,
                    $"Business Scrub must offer ten bombs with TX_450d. Link={session.Link.Position}, text={session.Dialogue.SourceTextId:x4}.");
                session.Dialogue.SubmitChoiceForValidation(choice);
                app.Step(1, Vector2.Zero);
                FailIf(session.Dialogue.SourceTextId != result || session.Inventory.Rupees != wallet || session.Inventory.Bombs != bombs,
                    $"Business Scrub choice {choice}: result TX_{session.Dialogue.SourceTextId:x4}, wallet {session.Inventory.Rupees}, bombs ${session.Inventory.Bombs:x2}.");
                session.Dialogue.Close();
                app.Step(2, Vector2.Zero);
            }
            Shop(0, 0x4507, 29, 0);
            session.Inventory.AddRupees(31);
            Shop(1, 0x4506, 60, 0);
            Shop(0, 0x4505, 30, 0x10);
            Shop(0, 0x4508, 30, 0x10);
            session.DebugTravel(0, 0x8e);
            session.Link.WarpTo(new(40, 24));
            for (int tick = 0; tick < 220 && !session.Dialogue.IsOpen; tick++)
                app.Step(1, Vector2.Zero);
            FailIf(session.Rooms.ActiveGroup != 4 || session.RoomId != 0x37 ||
                session.Dialogue.SourceTextId != 0x0202 || session.DisabledObjects != 0 ||
                session.Memory.ReadField("wMenuDisabled") != 0,
                $"The $0:8e stair at $12 must show the dungeon title at $4:37/$9d and release control. Got {session.Rooms.ActiveGroup}:{session.RoomId:x2} at {session.Link.Position}.");
        }
        finally { root.Free(); }
    }

    private async System.Threading.Tasks.Task ValidateSeasonsSnakesRemainsEntranceRom()
    {
        var root = StartSeasonsAfterImpa(false, persistSaveData: true);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            session.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
            session.Inventory.SelectSatchelSeeds(0);
            session.Inventory.EquipA(TreasureId.SeedSatchel);
            session.DebugTravel(0, 0x8d);
            session.Link.WarpTo(new(72, 56));
            void Enter()
            {
                for (int tick = 0; tick < 100 && !session.Transitions.IsTransitioning; tick++)
                    app.Step(1, Vector2.Up);
                for (int tick = 0; tick < 100 && session.RoomId != 0x39; tick++)
                    app.Step(1, Vector2.Zero);
                FailIf(session.RoomId != 0x39 || session.Link.Position != new Vector2(248, 248),
                    "$4:39 must load the packed $ff destination before Link initializes the entrance walk.");
                var camera = LargeCaveEntranceCamera(session.Room, OracleGame.Seasons);
                for (int tick = 0; tick < 160; tick++)
                {
                    app.Step(1, Vector2.Zero);
                    Vector2 origin = -session.Transitions.WorldToGameplayScreen(Vector2.Zero);
                    FailIf(origin != camera, $"Snake's Remains entrance update {tick + 1}: camera {origin}, ROM {camera}, Link {session.Link.Position}.");
                }
                FailIf(session.Rooms.ActiveGroup != 4 || session.RoomId != 0x39 ||
                    session.Rooms.CurrentDungeonIndex != 2 || session.Dialogue.SourceTextId != 0x0202 ||
                    !session.Dialogue.IsOpen || session.Save.RespawnGroup != 4 || session.Save.RespawnRoom != 0x39,
                    $"Snake's Remains south entrance must show TX_0202 and set the checkpoint. Got {session.Rooms.ActiveGroup}:{session.RoomId:x2} at {session.Link.Position}, text {session.Dialogue.SourceTextId:x4}.");
                session.Dialogue.Close();
                app.Step(32, Vector2.Zero);
            }
            Enter();
            var torches = session.Entities.Entities<LightableTorchRoomEntity>();
            FailIf(!torches.Select(torch => torch.PackedPosition).SequenceEqual(new[] { 0x24, 0x2a }) ||
                session.Room.TemporaryBackgroundPaletteOffset != -16 || session.Room.Layout[7] != 0x78,
                "Unsolved $4:39 must start dark with shutter $07 and torch parts at $24 and $2a.");

            var native = new BraceletRom(session.Room, session.Link.PrecisePosition, 0,
                session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native.SetNativeByte(0xcc49, 4);
            native.SetNativeByte(0xcc4a, 4);
            // execute miscellaneous1.s:d4MinibossRoom in the retail interactions loop.
            native.SetNativeByte(0xd240, 1);
            native.SetNativeByte(0xd241, 0x6b);
            native.SetNativeByte(0xd242, 0x1d);
            native.AdvanceInteractions(session.Entities.FrameCounter);
            FailIf(native.ReadNativeByte(0xd244) != 1 || native.ReadNativeByte(0xd341) != 0x1e ||
                native.ReadNativeByte(0xd342) != 0x14 || native.ReadNativeByte(0xd0c1) != 8,
                "Retail $6b:$1d must allocate the $1e:$14 shutter and PART $08.");
            byte lit = 0;
            await CaptureSeasonsOpeningScreen("snakes-remains-entrance", root.GetViewport());
            foreach (var torch in torches)
            {
                session.Link.WarpTo(torch.Position + Vector2.Down * 16);
                session.Link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                app.Step(80, Vector2.Zero);
                native.SetNativeByte(0xcca9, ++lit);
                native.AdvanceInteractions(session.Entities.FrameCounter);
                FailIf(session.Room.Layout[torch.PackedPosition] != 9 ||
                    session.Save.HasRoomFlag(4, 0x39, 0x80) != ((native.ReadNativeByte(0xc939) & 0x80) != 0),
                    $"$4:39 torch {torch.PackedPosition:x2} must light from a Satchel use and match the retail puzzle flag at count {lit}.");
            }
            FailIf(session.Room.Layout[7] != 0xa0 || !session.Save.HasRoomFlag(4, 0x39, 0x80),
                "Lighting both torches must open the north shutter and persist the solved flag.");
            session.Link.WarpTo(new(120, 144));
            for (int tick = 0; tick < 100 && !session.Transitions.IsTransitioning; tick++)
                app.Step(1, Vector2.Down);
            app.Step(160, Vector2.Zero);
            FailIf(session.Rooms.ActiveGroup != 0 || session.RoomId != 0x8d, "$4:39 must exit to $0:8d.");
            app.Step(12, Vector2.Down);
            Enter();
            FailIf(session.Entities.Entities<DarkRoomHandlerRoomEntity>().Count != 0 ||
                session.Entities.Entities<LightableTorchRoomEntity>().Count != 0 || session.Room.Layout[7] != 0xa0 ||
                session.Room.TemporaryBackgroundPaletteOffset is < 0 || session.Room.Layout[0x24] != 9 || session.Room.Layout[0x2a] != 9,
                "Re-entering the solved entrance must leave the north route open without spawning the puzzle.");
            for (int tick = 0; tick < 240 && session.RoomId == 0x39; tick++) app.Step(1, Vector2.Up);
            app.Step(100, Vector2.Zero);
            var shooters = session.Entities.Entities<FireballShooterRoomEntity>();
            FailIf(session.RoomId != 0x35 || session.Rooms.CurrentDungeonIndex != 2 || shooters.Count != 2 ||
                !shooters.Select(shooter => shooter.Position).SequenceEqual(new[] { new Vector2(56, 86), new Vector2(184, 86) }) ||
                shooters.Any(shooter => shooter.SubId != 0x81) || session.Entities.RoomEnemyCount != 2,
                $"North of the solved entrance, $4:35 must spawn two uncounted fireball shooters and two counted Zols. Got room {session.RoomId:x2}, shooters {shooters.Count}, count {session.Entities.RoomEnemyCount}.");
            Vector2 checkpoint = new(session.Save.RespawnX, session.Save.RespawnY);
            var resumed = new SnakesRemainsRoute(session, app).SaveQuitAndReopen(root);
            FailIf(resumed.Rooms.ActiveGroup != 4 || resumed.RoomId != 0x39 || resumed.Link.Position != checkpoint,
                $"Reopening the dungeon file must place Link at the recorded $4:39 checkpoint {checkpoint}.");
            Vector2 expectedOrigin = new BraceletRom(resumed.Room, checkpoint, 0, 0xff, game: OracleGame.Seasons).RevealCameraOrigin();
            await CaptureSeasonsOpeningScreen("snakes-remains-resumed-entrance", root.GetViewport());
            for (int tick = 0; tick <= 4; tick++)
            {
                if (tick != 0) app.Step(1, Vector2.Zero);
                Vector2 origin = -resumed.Transitions.WorldToGameplayScreen(Vector2.Zero);
                FailIf(origin != expectedOrigin, $"Reopened $4:39 update {tick}: camera {origin}, ROM {expectedOrigin}, Link {resumed.Link.Position}.");
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsShooterSlotReuse()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x35);
            session.Link.WarpTo(new(120, 144));
            app.Step(5, Vector2.Zero);
            var shooters = session.Entities.Entities<FireballShooterRoomEntity>();
            var slots = session.Entities.EnemySlots;
            FailIf(slots.At(3) is not FireballShooterRoomEntity shooter || shooter.SubId != 0x81,
                $"Expected a $4:35 shooter in ENEMY slot $03. Occupants: {string.Join(", ", slots.OccupiedSlots().Select(s => $"{s.Index:x2}={s.Entity.GetType().Name}"))}.");
            var route = new SnakesRemainsRoute(session, app);
            session.Inventory.GiveTreasure(TreasureId.Sword, 1);
            session.Inventory.EquipA(TreasureId.Sword);
            route.Fight<EnemyCharacter>();
            FailIf(!shooters.All(s => s.Finished && s.Counter1 == 0xff) || slots.IsReserved(3),
                "Clearing $4:35 must release the shooters with counter1=$ff.");
            route.MoveTo(120, 24);
            route.Cross(Vector2.Up, 4, 0x2f);
            FailIf(slots.At(3)?.Node is not ArrowMoblinCharacter { State: ArrowMoblinState.Moving, Counter: >= 0x30 and <= 0x6f },
                "$4:2f must reuse slot $03 for the first Arrow Moblin and initialize its movement timer.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsWestKeyRoute()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.Sword, 1);
            session.Inventory.EquipA(TreasureId.Sword);
            session.DebugTravel(4, 0x39);
            session.Link.WarpTo(new(120, 88));
            void WalkThrough(Vector2 direction, int destination)
            {
                for (int tick = 0; tick < 200 && !session.Scrolling; tick++) app.Step(1, direction);
                FailIf(!session.Scrolling || session.RoomId != destination,
                    $"D2 passage must reach ${destination:x2}. Got ${session.RoomId:x2} at {session.Link.Position}.");
                for (int tick = 0; tick < 160 && session.Scrolling; tick++) app.Step(1, Vector2.Zero);
            }
            WalkThrough(Vector2.Left, 0x38);
            for (int tick = 0; tick < 160 && session.Link.Position.X > 120; tick++) app.Step(1, Vector2.Left);
            WalkThrough(Vector2.Up, 0x34);
            var entities = session.Entities;
            FailIf(entities.Entities<RopeCharacter>().Count != 4 || entities.RoomEnemyCount != 4,
                "The north exit of $4:38 must enter the four-Rope key room.");
            // keep the passage and reward physical. Stage the combatants on the original southern floor.
            for (int swing = 0; swing < 6 && entities.Entities<RopeCharacter>().Any(rope => !rope.IsDead); swing++)
            {
                session.Link.WarpTo(new(120, 152));
                session.Link.Face(Vector2I.Up);
                foreach (var rope in entities.Entities<RopeCharacter>().Where(rope => !rope.IsDead))
                    rope.Position = new(120, 136);
                app.Step(2, Vector2.Zero);
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                app.Step(32, Vector2.Zero);
            }
            for (int tick = 0; tick < 300 && !entities.Entities<GroundTreasurePickup>().Any(key => key.State == PickupState.Waiting); tick++)
                app.Step(1, Vector2.Zero);
            var key = entities.Entities<GroundTreasurePickup>().SingleOrDefault();
            FailIf(key is not { State: PickupState.Waiting } || key.Position != new Vector2(120, 88) ||
                session.Save.HasRoomFlag(4, 0x34, OracleSaveData.RoomFlagItem),
                "Defeating the Ropes must drop the small key at $57 and leave collection pending.");
            session.Link.WarpTo(new(120, 104));
            app.Step(20, Vector2.Up);
            FailIf(session.Inventory.GetDungeonSmallKeys(2) != 1 || !session.Save.HasRoomFlag(4, 0x34, OracleSaveData.RoomFlagItem),
                "Link must collect the falling key for dungeon $02.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsTimedKeyRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool occupied in new[] { false, true })
            CheckTimedKeyScroll(batched, occupied);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x2d);
            var native = new BraceletRom(session.Room, session.Link.PrecisePosition, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native.SetNativeByte(0xcc49, 4);
            native.SetNativeByte(0xcc4a, 4);
            native.SetNativeByte(session.Memory.FieldAddress("wDungeonIndex"), 2);
            native.SetNativeByte(0xd240, 1);
            native.SetNativeByte(0xd241, 0x20);
            native.SetNativeByte(0xd24b, 0x58);
            native.SetNativeByte(0xd24d, 0x78);
            int expired = 0;
            for (int tick = 1; tick <= 1700; tick++)
            {
                app.StepLogicalUpdates(1, Vector2.Zero);
                native.AdvanceInteractions(session.Entities.FrameCounter);
                FailIf(session.Room.Layout[0x57] != native.ReadNativeByte(0xcf57),
                    $"D2 disappearing small key chest differs on update {tick}: tile {session.Room.Layout[0x57]:x2}, retail {native.ReadNativeByte(0xcf57):x2}.");
                if (session.Room.Layout[0x57] == 0xa0) { expired = tick; break; }
            }
            FailIf(expired < 7 * 240 || session.Save.HasRoomFlag(4, 0x2d, 0x20), "A timeout must remove only the unopened chest tile.");
            session.DebugTravel(4, 0x34);
            session.DebugTravel(4, 0x2d);
            session.Link.WarpTo(new(120, 104));
            session.Link.Face(Vector2I.Up);
            app.StepLogicalUpdates(16, Vector2.Up);
            app.StepLogicalUpdates(2, Vector2.Zero);
            app.StepLogicalUpdates(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
            app.StepLogicalUpdates(45, Vector2.Zero);
            FailIf(!session.Save.HasRoomFlag(4, 0x2d, 0x20) || session.Inventory.GetDungeonSmallKeys(2) != 1,
                $"After a timeout the chest must grant one D2 key. Link {session.Link.Position}, tile {session.Room.Layout[0x57]:x2}, flag {session.Save.GetRoomFlags(4, 0x2d):x2}, keys {session.Inventory.GetDungeonSmallKeys(2)}.");
        }
        finally { root.Free(); }
    }

    private void CheckTimedKeyScroll(bool batched, bool occupied)
    {
        const int group = 4, source = 0x33, destination = 0x2d;
        const int first = 0xd240, second = 0xd340, third = 0xd440;
        int script = occupied ? second : first, state = script + 4, counter = script + 6;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(group, source);
            FailIf(!s.Rooms.TryGetNeighbor(Vector2I.Up, out int neighbor) || neighbor != destination,
                "D2 timed chest must be north of $4:33.");
            s.Link.WarpTo(new(120, 24));
            var native = new BraceletRom(s.Room, s.Link.Position, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            var streams = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
            if (occupied)
            {
                // The scrub allocates its bush in $d4 before the warp-title controller vacates $d3.
                native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), group);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"), source);
                native.SetNativeByte(s.Memory.FieldAddress("wDungeonIndex"), 2);
                native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
                native.ParseObjectAddress(streams.Root(group, source));
                native.AdvanceInteractions(s.FrameCounter);
                app.StepLogicalUpdates(1, Vector2.Zero);
                FailIf(native[first + 1] != InteractionId.BusinessScrub || native[first + 2] != 9 || native[second] != 0 ||
                    native[third + 1] != InteractionId.BusinessScrub || native[third + 2] != 0x80 ||
                    s.Entities.InteractionSlots.At(2) is not BusinessScrubRoomEntity || s.Entities.InteractionSlots.Resolve(3) != null ||
                    s.Entities.InteractionSlots.At(4) is not BusinessScrubBushRoomEntity,
                    "$4:33 must retain INTERAC $ce:$09 and $ce:$80 around the vacated $dc:$0c slot.");
            }
            else s.Entities.Clear();
            s.Link.WarpTo(new(120, 6));
            s.Transitions.BeginValidationScroll(s.Link, Vector2I.Up, destination);
            native.BeginScroll();
            native.CopyRoom(s.Room);
            native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), group);
            native.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"), destination);
            native.SetNativeByte(s.Memory.FieldAddress("wDungeonIndex"), 2);
            native.ParseObjectAddress(streams.Root(group, destination));
            int tick = 0;
            void Compare()
            {
                FailIf(s.Entities.InteractionSlots.At((script >> 8) - 0xd0) is not SeasonsDungeonScriptRoomEntity ||
                    native[script + 1] != InteractionId.DungeonScript ||
                    s.Memory.ReadWramByte(script + 1) != native[script + 1] ||
                    s.Memory.ReadWramByte(state) != native[state] || s.Memory.ReadWramByte(counter) != native[counter],
                    $"D2 $4:2d INTERAC $20 at ${script:x4} update {tick}, batch={batched}: state {s.Memory.ReadWramByte(state)}/{native[state]}, " +
                    $"wait {s.Memory.ReadWramByte(counter)}/{native[counter]}.");
            }
            Compare();
            int scrollUpdates = s.Transitions.ScrollTotalFrames;
            app.StepLogicalUpdates(scrollUpdates + 1, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                tick++;
                if (tick > scrollUpdates)
                {
                    native.FinishScroll();
                    native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
                }
                native.AdvanceInteractions(s.FrameCounter);
                Compare();
            });
            FailIf(s.Transitions.ScrollActive || native[counter] != 239,
                "The first ordinary update must decrement the 240-update wait exactly once.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsEssenceReturn()
    {
        CheckSnakesRemainsEssenceReturn(false);
        CheckSnakesRemainsEssenceReturn(true);
    }

    private void CheckSnakesRemainsEssenceReturn(bool linked)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.Essence, 0);
            session.Save.SetLinkedGame(linked);
            session.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
            session.DebugTravel(4, 0x2c);
            var essence = session.Entities.Entities<DungeonEssence>().Single();
            FailIf(essence.EssenceIndex != 1 || essence.ExitWarp is not
            { SourceGroup: 4, SourceRoom: 0x2c, DestinationGroup: 0, DestinationRoom: 0x8d, DestinationPosition: 0x24, DestinationTransition: 1 },
                "Gift of Time must select the second Essence warp.");
            session.Link.WarpTo(new(104, 88));
            for (int i = 0; i < 200 && !session.Dialogue.IsOpen; i++) app.Step(1, Vector2.Up);
            FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x000f ||
                !session.Dialogue.CurrentMessage.Contains("Gift of Time", StringComparison.Ordinal) ||
                !session.Save.HasRoomFlag(4, 0x2c, 0x20) || session.Inventory.Essences != 3,
                "Gift of Time must grant bit 1, keep Fertile Soil, and show TX_000f.");
            session.Dialogue.Close();
            for (int i = 0; i < 1500 && !session.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
            int advice = linked ? 0x1722 : 0x1707;
            FailIf(session.Rooms.ActiveGroup != 0 || session.RoomId != 0x8d || !session.Dialogue.IsOpen ||
                session.Dialogue.SourceTextId != advice || !session.Save.HasRoomFlag(0, 0x8d, 0x40),
                $"Gift of Time must return to $0:8d and play TX_{advice:x4}. Got {session.Rooms.ActiveGroup}:{session.RoomId:x2}, text {session.Dialogue.SourceTextId:x4}.");
            session.Dialogue.Close();
            app.Step(180, Vector2.Zero);
            FailIf(session.DisabledObjects != 0 || session.Hud.StatusBarHidden || session.Fading,
                "Maku must return control and the HUD after the second Essence.");
            session.DebugTravel(0, 0x8d);
            app.Step(180, Vector2.Zero);
            FailIf(session.Dialogue.IsOpen || session.DisabledObjects != 0 || session.Hud.StatusBarHidden,
                "The Maku cutscene must retire on a second visit to the cleared exterior.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsWallSparksRom()
    {
        CompareSnakesRemainsEnemies(0x23, EnemyId.Spark, 2, 180);
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            root.LoadDebugRoom(4, 0xa8);
            var session = root._gameplaySession!;
            var world = session.Entities;
            var player = root._scene.Player;
            player.WarpTo(new(120, 144));
            player.BeginCutsceneControl();
            var slots = world.EnemySlots.OccupiedSlots().Where(e => e.Entity.Node is SparkCharacter).ToArray();
            FailIf(slots.Length != 2, "Ages $4:a8 must load both original wall Sparks.");
            var placement = SharedNativeEnemyReference(session.Rooms, player, EnemyId.Spark);
            placement[0xcc05] = 2; // Ages checkSkipPointer admits room pointers only on this source boundary.
            placement[0xcd00] = 0;
            placement.GeneratePlacementBuffer();
            placement.ParseObjectAddress(0x6cfb); // Ages group4Mapa8ObjectData
            var native = SharedNativeEnemyReference(session.Rooms, player, EnemyId.Spark);
            foreach (var (entity, index) in slots)
            {
                int at = 0xd080 + index * 0x100;
                native[at] = 3; native[at + 1] = EnemyId.Spark;
                native.Word(at + 10, (int)entity.Node.Position.Y << 8);
                native.Word(at + 12, (int)entity.Node.Position.X << 8);
                FailIf(placement[at + 1] != EnemyId.Spark || world.EnemySlots.ReadPublishedEnabled(entity) != placement[at],
                    $"Ages Spark slot ${at:x4} actual={world.EnemySlots.ReadPublishedEnabled(entity)}, native={placement[at]:x2}, id={placement[at+1]:x2}; native slots="+string.Join(",",Enumerable.Range(0,16).Where(i=>placement[0xd080+i*256]!=0).Select(i=>$"{i}:{placement[0xd081+i*256]:x2}/{placement[0xd080+i*256]:x2}")));
                CompareSparkSlot((SparkCharacter)entity.Node, native, at, "Ages allocation");
            }
            var app = new ApplicationValidationFixture(root);
            for (int visit = 0; visit < 60; visit++)
            {
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                native[0xffb0] = native[0xd00b] = (byte)player.Position.Y;
                native[0xffb1] = native[0xd00d] = (byte)player.Position.X;
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                foreach (var (entity, index) in slots)
                    CompareSparkSlot((SparkCharacter)entity.Node, native, 0xd080 + index * 0x100, $"Ages update {visit}");
            }
        });
    }

    private static void CompareSparkSlot(SparkCharacter actor, BraceletRom native, int at, string context)
    {
        if (actor.Visible && actor.Initialized)
            FailIf((0x80 | ObjectDrawPriority.ToVisibleBucket(actor.ZIndex)) != native[at+0x1a],
                $"{context}: Spark drawn priority differs from source {native[at+0x1a]}.");
        FailIf(actor.Health != native[at + 0x29] || actor.NativeState != native[at + 4] || actor.Angle != native[at + 9] ||
            actor.Position != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f) ||
            actor.Visible != ((native[at + 0x1a] & 0x80) != 0) || actor.Animation.RemainingUpdates != native[at + 0x20] ||
            actor.AnimationParameter != native[at + 0x21],
            $"{context} Spark slot ${at:x4}: HP {actor.Health}/{native[at+0x29]}, state {actor.NativeState}/{native[at+4]}, " +
            $"angle {actor.Angle}/{native[at+9]}, position {actor.Position}/{new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)}, " +
            $"animation {actor.Animation.RemainingUpdates}/{native[at+0x20]}, parameter {actor.AnimationParameter}/{native[at+0x21]}.");
    }
    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsPolsVoiceRom() => CompareSnakesRemainsEnemies(0x25, EnemyId.PolsVoice, 4, 100);

    private void CompareSnakesRemainsEnemies(int room, int id, int expectedCount, int updates)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, room);
            session.Link.WarpTo(new(120, 144));
            var slots = session.Entities.EnemySlots.OccupiedSlots()
                .Where(slot => slot.Entity.Node is SparkCharacter or PolsVoiceCharacter).ToArray();
            FailIf(slots.Length != expectedCount, $"Room $4:${room:x2} must construct {expectedCount} ENEMY ${id:x2} slots.");
            var native = new BraceletRom(session.Room, session.Link.Position, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native[0xcc08] = 0x85;
            if (id == EnemyId.Spark)
            {
                var placement = new BraceletRom(session.Room, session.Link.Position, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
                placement.LoadSave(session.Save);
                placement[0xcd00] = 0;
                placement.GeneratePlacementBuffer();
                placement.ParseObjectAddress(0x721a); // Seasons group4Map23ObjectData
                foreach (var (entity, index) in slots)
                {
                    int at = 0xd080 + index * 256;
                    FailIf(placement[at + 1] != EnemyId.Spark || session.Entities.EnemySlots.ReadPublishedEnabled(entity) != placement[at],
                        $"Seasons Spark slot ${at:x4} actual={session.Entities.EnemySlots.ReadPublishedEnabled(entity)}, native={placement[at]:x2}, id={placement[at+1]:x2}; native slots="+string.Join(",",Enumerable.Range(0,16).Where(i=>placement[0xd080+i*256]!=0).Select(i=>$"{i}:{placement[0xd081+i*256]:x2}/{placement[0xd080+i*256]:x2}")));
                }
            }
            foreach (var (entity, index) in session.Entities.EnemySlots.OccupiedSlots())
            {
                if (entity.Node is not FireballShooterRoomEntity shooter) continue;
                int at = 0xd080 + index * 0x100;
                native[at] = 3;
                native[at + 1] = EnemyId.FireballShooter;
                native[at + 2] = (byte)shooter.SubId;
                native[at + 11] = (byte)shooter.Position.Y;
                native[at + 13] = (byte)shooter.Position.X;
            }
            foreach (var (entity, index) in slots)
            {
                var actor = (EnemyCharacter)entity.Node;
                int at = 0xd080 + index * 0x100;
                native[at] = 3;
                native[at + 1] = (byte)id;
                native.Word(at + 10, (int)actor.Position.Y << 8);
                native.Word(at + 12, (int)actor.Position.X << 8);
                if (actor is SparkCharacter spark) CompareSparkSlot(spark, native, at, "Seasons allocation");
                if (actor is PolsVoiceCharacter pols)
                    FailIf(pols.Health != native[at + 0x29], $"Pols Voice slot {index}: health must remain zero during allocation.");
            }
            int airborne = 0;
            for (int tick = 0; tick < updates; tick++)
            {
                var rng = session.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                native[0xd00b] = (byte)session.Link.Position.Y;
                native[0xd00d] = (byte)session.Link.Position.X;
                native[0xffae] = native[0xd00b];
                native[0xffaf] = native[0xd00d];
                app.Step(1, Vector2.Zero);
                native.AdvanceEnemies(session.Entities.FrameCounter);
                foreach (var (entity, index) in slots)
                {
                    var actor = (EnemyCharacter)entity.Node;
                    int at = 0xd080 + index * 0x100;
                    var expected = new Vector2(native[at + 13], native[at + 11]);
                    int angle = actor is SparkCharacter spark ? spark.Angle : ((PolsVoiceCharacter)actor).Angle;
                    FailIf(actor.Position.Floor() != expected || angle != native[at + 9],
                        $"ENEMY ${id:x2} slot {index}, update {tick}: position {actor.Position}, angle {angle}, retail {expected}, {native[at + 9]}.");
                    if (actor is SparkCharacter wallSpark) CompareSparkSlot(wallSpark, native, at, $"Seasons update {tick}");
                    if (actor is PolsVoiceCharacter pols)
                    {
                        if (pols.ZHigh < 0) airborne++;
                        FailIf((int)pols.State != native[at + 4] || pols.Counter != native[at + 6] ||
                            pols.ZFixed != (short)native.Word(at + 14) || pols.Health != native[at + 0x29],
                            $"Pols Voice slot {index}, update {tick}: state/counter/Z {(int)pols.State}/{pols.Counter}/{pols.ZFixed}, retail {native[at + 4]}/{native[at + 6]}/{(short)native.Word(at + 14)}.");
                    }
                }
            }
            FailIf(id == EnemyId.PolsVoice && airborne == 0, "The Pols Voice comparison must cover airborne movement.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsFacadeVolcanoRockRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x2d);
            app.Step(8, Vector2.Zero);
            var position = new Vector2(120, 88);
            var rock = session.Entities.Spawn<VolcanoRock>(new VolcanoRockSpawn(position));
            int at = 0xd0c0 + rock.PartSlot * 256;
            var native = new BraceletRom(session.Room, session.Link.Position, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native[0xcc08] = 0x85;
            native[at] = 1;
            native[at + 1] = 0x11;
            native[at + 2] = 1;
            native[at + 11] = (byte)position.Y;
            native[at + 13] = (byte)position.X;
            native.RevealCameraOrigin();
            var rng = session.Random.CaptureState();
            native[0xff94] = rng.Rng1;
            native[0xff95] = rng.Rng2;
            bool impact = false;
            for (int tick = 0; tick < 300; tick++)
            {
                app.Step(1, Vector2.Zero);
                native.AdvanceParts();
                if (native[at] == 0)
                {
                    FailIf(!rock.Finished || !impact, "The native rock must finish its impact animation before deletion.");
                    return;
                }
                impact |= rock.State == 5;
                var xy = new Vector2(native[at + 13], native[at + 11]);
                FailIf(rock.Finished || rock.State != native[at + 4] || rock.Counter != native[at + 6] ||
                    rock.Position.Floor() != xy || rock.Angle != native[at + 9] ||
                    rock.Z != (sbyte)native[at + 15] || rock.SpeedZ != (short)native.Word(at + 0x14),
                    $"PART $11:$01 update {tick}: state {rock.State}/{native[at + 4]}, position {rock.Position}/{xy}, Z {rock.Z}/{(sbyte)native[at + 15]}, speedZ {rock.SpeedZ}/{(short)native.Word(at + 0x14)}, counter {rock.Counter}/{native[at + 6]}.");
            }
            throw new InvalidOperationException("Facade's rock exceeded its launch, descent and impact sequence.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsOwl()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            session.Inventory.GiveTreasure(TreasureId.MysterySeeds, 8);
            session.Inventory.SelectSatchelSeeds(4);
            session.Inventory.EquipA(TreasureId.SeedSatchel);
            session.DebugTravel(4, 0x28);
            var owl = session.Entities.Entities<OwlStatueRoomEntity>().Single();
            FailIf(owl.Position != new Vector2(184, 24) || session.Entities.Entities<MovingPlatformRoomEntity>().Count != 3,
                "The boss-door approach must construct the $1b owl and three platforms across the pit.");
            session.Link.WarpTo(new(184, 40));
            app.Step(12, Vector2.Up);
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
            bool sparkled = false;
            for (int tick = 0; tick < 120 && !session.Dialogue.IsOpen; tick++)
            {
                app.Step(1, Vector2.Zero);
                sparkled |= session.Entities.Entities<InteractionSparkleEffect>().Any(sparkle => sparkle.Subid == 5);
            }
            FailIf(!sparkled || session.Dialogue.SourceTextId != 0x390d || owl.Counter != 22 ||
                !session.Dialogue.CurrentMessage.Contains("When the mouth", StringComparison.Ordinal),
                $"The owl must spawn $84:$05 and give the native Dodongo hint at counter $16. Text {session.Dialogue.SourceTextId:x4}, counter {owl.Counter}, sparkles {sparkled}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsPlatformsRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x27);
            var slots = session.Entities.InteractionSlots.OccupiedSlots()
                .Where(slot => slot.Entity.PresentationNode is MovingPlatformRoomEntity).ToArray();
            (byte Sub, int X, int Y)[] placed = [(0x05, 96, 48), (0x09, 40, 80), (0x15, 112, 128), (0x1b, 144, 104)];
            FailIf(slots.Length != placed.Length, "$4:27 must allocate all four moving platforms from the object stream.");
            // hold the Keese while Link rides the first platform. The retail comparison runs the interaction pass.
            session.Memory.SetField("wDisabledObjects", 4);
            session.Link.WarpTo(new(96, 43));
            var native = new BraceletRom(session.Room, session.Link.Position, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native.SetNativeByte(session.Memory.FieldAddress("wDungeonIndex"), 2);
            for (int i = 0; i < placed.Length; i++)
            {
                var (sub, x, y) = placed[i];
                int address = 0xd040 + slots[i].Index * 256;
                native[address] = 1;
                native[address + 1] = 0x79;
                native[address + 2] = sub;
                native.Word(address + 10, y * 256);
                native.Word(address + 12, x * 256);
            }
            session.Entities.ObjectGraphics.ClearResidentHeaders();
            int graphicsHeaders = session.Memory.FieldAddress("wLoadedObjectGfx");
            for (int i = 0; i < 16; i++) native.SetNativeByte(graphicsHeaders + i, 0);
            byte header = InteractionGraphicsHeaders.For(session.Rooms.AssetRoot).Get(InteractionId.MovingPlatform, 5);
            bool rode = false;
            for (int tick = 0; tick < 240; tick++)
            {
                app.Step(1, Vector2.Zero);
                native.AdvanceInteractions(session.Entities.FrameCounter);
                if (tick == 0)
                    FailIf(!Enumerable.Range(0, 8).Any(slot => session.Memory.ReadWramByte(graphicsHeaders + slot * 2) == header) ||
                        !Enumerable.Range(0, 8).Any(slot => native.ReadNativeByte(graphicsHeaders + slot * 2) == header),
                        "The original $79 moving platforms must load their common native source header.");
                for (int i = 0; i < placed.Length; i++)
                {
                    var actor = (MovingPlatformRoomEntity)slots[i].Entity.PresentationNode!;
                    int address = 0xd040 + slots[i].Index * 256;
                    var captured = TasObjectSlots.Capture(root._gameplaySession!, session.Link, true).Slots["interaction"][slots[i].Index];
                    foreach (var (field, expected) in new (string, int)[]
                    {
                        ("enabled", native[address]), ("id", native[address + 1]), ("subid", native[address + 2]),
                        ("state", native[address + 4]), ("substate", native[address + 5]), ("counter1", native[address + 6]),
                        ("speed", native[address + 0x10]), ("var32", native[address + 0x32]),
                        ("collision_radius_y", native[address + 0x26]), ("collision_radius_x", native[address + 0x27]),
                        ("visible_flags", native[address + 0x1a]), ("x_fixed", native.Word(address + 12)), ("y_fixed", native.Word(address + 10))
                    })
                        FailIf(!captured.fields.TryGetValue(field, out object? observed) || observed is null ||
                            Convert.ToInt32(observed) != expected, $"Actual Seasons moving platform {field} differs.");
                    if (actor.Moving)
                        FailIf(!captured.fields.TryGetValue("angle", out object? angle) ||
                            Convert.ToInt32(angle) != native[address + 9], "Actual Seasons moving platform angle differs.");
                    var xy = new Vector2(native.Word(address + 12) / 256f, native.Word(address + 10) / 256f);
                    FailIf(actor.PrecisePosition != xy || actor.Counter != native[address + 6] ||
                        actor.Angle != native[address + 9] || actor.Moving != (native[address + 5] != 0),
                        $"$4:27 platform ${placed[i].Sub:x2} at update {tick}: XY {actor.PrecisePosition}/{xy}, counter {actor.Counter}/{native[address + 6]}, angle {actor.Angle}/{native[address + 9]}.");
                    if (i == 0 && actor.Moving && actor.LinkRiding) rode = true;
                }
            }
            FailIf(!rode, "Link must ride the $05 platform when its first wait expires.");
            var outgoing = (MovingPlatformRoomEntity)slots[0].Entity.PresentationNode!;
            int outgoingAt = 0xd040 + slots[0].Index * 256;
            byte culled = NativeScrollDrawFlags(OracleGame.Seasons, 2, native[outgoingAt + 0x1a],
                new Vector2(native[outgoingAt + 0x0d], native[outgoingAt + 0x0b]), new Vector2(512, 0), outgoingAt);
            outgoing.ClearNativeScrollVisibility();
            FailIf(culled != 0 || outgoing.NativeVisibleFlags != culled || outgoing.Visible,
                "Seasons platform must clear the full outgoing draw byte.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsBladeTrapsRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x31);
            var traps = session.Entities.EnemySlots.OccupiedSlots()
                .Where(slot => slot.Entity.Node is GiantBladeTrapCharacter).ToArray();
            FailIf(!traps.Select(slot => ((GiantBladeTrapCharacter)slot.Entity.Node).Record.SubId)
                .SequenceEqual(new[] { 3, 2 }), "The $4:31 object program must allocate $2a:$03 before $2a:$02.");
            var native = new BraceletRom(session.Room, session.Link.Position, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native[0xcc08] = 0x85;
            foreach (var (entity, index) in traps)
            {
                var trap = (GiantBladeTrapCharacter)entity.Node;
                int address = 0xd080 + index * 0x100;
                native[address] = 3;
                native[address + 1] = 0x2a;
                native[address + 2] = (byte)trap.Record.SubId;
                native.Word(address + 10, (int)trap.Position.Y * 256);
                native.Word(address + 12, (int)trap.Position.X * 256);
                FailIf(trap.Health != native[address + 0x29] || trap.Health != 0,
                    "$4:31 Giant Blade Trap allocation must leave health zero until the state-zero visit.");
            }
            int[] turns = new int[traps.Length];
            for (int tick = 0; tick < 240; tick++)
            {
                app.Step(1, Vector2.Zero);
                native.AdvanceEnemies(session.Entities.FrameCounter);
                for (int i = 0; i < traps.Length; i++)
                {
                    var trap = (GiantBladeTrapCharacter)traps[i].Entity.Node;
                    int address = 0xd080 + traps[i].Index * 0x100;
                    if (trap.State == 10 && trap.Counter == 1) turns[i]++;
                    var xy = new Vector2(native.Word(address + 12) / 256f, native.Word(address + 10) / 256f);
                    FailIf(trap.State != native[address + 4] || trap.Counter != native[address + 6] ||
                        trap.Angle != native[address + 9] || trap.Speed != native[address + 16] ||
                        trap.Health != native[address + 0x29] || trap.Position != xy,
                        $"$4:31 trap $2a:${trap.Record.SubId:x2} at update {tick}: state {trap.State}/{native[address + 4]}, counter {trap.Counter}/{native[address + 6]}, angle {trap.Angle}/{native[address + 9]}, speed {trap.Speed}/{native[address + 16]}, position {trap.Position}/{xy}.");
                }
            }
            FailIf(turns.Any(count => count < 2), "Each $4:31 trap must complete multiple wall turns in its own direction.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsTreasureRooms()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.Sword, 1);
            session.Inventory.EquipA(TreasureId.Sword);
            session.Inventory.RefillHealth();

            void OpenChest(int room, int packed)
            {
                var below = new Vector2((packed & 15) * 16 + 8, (packed >> 4) * 16 + 24);
                session.Link.WarpTo(below);
                app.Step(16, Vector2.Up);
                app.Step(2, Vector2.Zero);
                FailIf(session.Link.FacingVector != Vector2I.Up || !session.Link.FacesTileWallForInteraction,
                    $"D2 ${room:x2} chest approach: Link {session.Link.Position}, facing {session.Link.FacingVector}, touching chest {session.Link.FacesTileWallForInteraction}, underfoot ${session.Room.GetMetatile(session.Link.Position):x2}, text {session.Dialogue.IsOpen}/${session.Dialogue.SourceTextId:x4}, disabled ${session.DisabledObjects:x2}, health {session.Inventory.HealthQuarters}.");
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                app.Step(45, Vector2.Zero);
                FailIf(session.Room.Layout[packed] != ChestDatabase.OpenedTile ||
                    !session.Save.HasRoomFlag(4, room, OracleSaveData.RoomFlagItem),
                    $"D2 ${room:x2} chest ${packed:x2} must open from its south side. Link {session.Link.Position}, tile ${session.Room.Layout[packed]:x2}.");
                session.Dialogue.Close();
                for (int tick = 0; tick < 100 && session.DisabledObjects != 0; tick++)
                    app.Step(1, Vector2.Zero);
            }

            session.DebugTravel(4, 0x2a);
            app.Step(4, Vector2.Zero);
            FailIf(session.Entities.Entities<ArrowMoblinCharacter>().Count != 2 ||
                session.Entities.RoomEnemyCount != 2 || session.Room.Layout[0x5b] == ChestDatabase.ClosedTile,
                "The Bracelet must wait for both $20:$00 Moblins in $4:2a.");
            // stage the two archers on original floor to isolate the Sword, death PART and chest handoff.
            for (int swing = 0; swing < 6 && session.Entities.RoomEnemyCount > 0; swing++)
            {
                session.Link.WarpTo(new(104, 120));
                session.Link.Face(Vector2I.Up);
                foreach (var actor in session.Entities.Entities<ArrowMoblinCharacter>().Where(enemy => !enemy.IsDead))
                    actor.Position = new(104, 104);
                app.Step(2, Vector2.Zero);
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                app.Step(35, Vector2.Zero);
            }
            for (int tick = 0; tick < 80 && session.Room.Layout[0x5b] != ChestDatabase.ClosedTile; tick++)
                app.Step(1, Vector2.Zero);
            FailIf(session.Entities.RoomEnemyCount != 0 || session.Room.Layout[0x5b] != ChestDatabase.ClosedTile,
                $"Both source archer deaths must reveal the Bracelet at $5b. Count {session.Entities.RoomEnemyCount}, tile {session.Room.Layout[0x5b]:x2}.");
            OpenChest(0x2a, 0x5b);
            FailIf(!session.Inventory.HasTreasure(TreasureId.Bracelet), "The $4:2a chest must grant the Bracelet.");

            session.DebugTravel(4, 0x2b);
            app.Step(4, Vector2.Zero);
            FailIf(session.Entities.Entities<HardhatBeetleCharacter>().Count != 2, "$4:2b must create two ordinary Hardhat Beetles.");
            CheckHardhatThrownPotResponse(session.Entities, session.Link, session.Entities.Entities<HardhatBeetleCharacter>()[1]);
            session.Inventory.EquipA(TreasureId.Bracelet);
            session.Link.WarpTo(new(120, 72));
            app.Step(12, Vector2.Up);
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
            app.Step(11, Vector2.Down, held: ["attack"]);
            app.Step(20, Vector2.Zero);
            FailIf(!session.Link.IsCarryingObject || session.Room.Layout[0x37] == 0x10,
                "The newly obtained Bracelet must lift the dungeon pot immediately south of the Map.");
            app.Step(1, Vector2.Down, held: ["attack"], pressed: ["attack"]);
            app.Step(60, Vector2.Zero);
            OpenChest(0x2b, 0x27);
            FailIf(!session.Inventory.HasDungeonMap(2), "$4:2b must grant the Snake's Remains map.");

            session.DebugTravel(4, 0x24);
            app.Step(4, Vector2.Zero);
            FailIf(session.Entities.Entities<RopeCharacter>().Count != 5 ||
                session.Entities.Entities<BladeTrapCharacter>().Count != 2,
                "$4:24 must construct five Ropes and two Blade Traps around the Boss Key.");
            OpenChest(0x24, 0x6d);
            FailIf(!session.Inventory.HasDungeonBossKey(2) || session.Inventory.HasDungeonBossKey(1),
                "The $4:24 chest must grant the Boss Key only to Snake's Remains.");
            int keys = session.Inventory.GetDungeonSmallKeys(2);
            session.DebugTravel(4, 0x31);
            OpenChest(0x31, 0x44);
            FailIf(session.Inventory.GetDungeonSmallKeys(2) != keys + 1, "The chest between the blade traps must grant a D2 key.");
            int wallet = session.Inventory.Rupees;
            foreach (var (id, chest, rupees) in new[] { (0x38, 0x42, 5), (0x1f, 0x7b, 10) })
            {
                session.DebugTravel(4, id);
                OpenChest(id, chest);
                wallet += rupees;
                FailIf(session.Inventory.Rupees != wallet, $"The $4:{id:x2} chest must grant {rupees} rupees.");
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSnakesRemainsRupeeRoomRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x2e);
            session.Link.WarpTo(new(56, 40));
            app.Step(2, Vector2.Zero);
            var native = new BraceletRom(session.Room, session.Link.PrecisePosition, 0, session.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(session.Save);
            native.SetNativeByte(0xd240, 1);
            native.SetNativeByte(0xd241, 0x1d);
            native.AdvanceInteractions(session.Entities.FrameCounter);
            var seed = session.Entities.Random.CaptureState();
            native[0xff94] = seed.Rng1;
            native[0xff95] = seed.Rng2;
            // cross from the upper-left empty corner onto the first two rupee tiles.
            foreach (int packed in new[] { 0x24, 0x25 })
            {
                for (int tick = 0; tick < 48 && session.Room.Layout[packed] != 0xa0; tick++) app.Step(1, Vector2.Right);
                native.SetNativeByte(session.Memory.FieldAddress("wActiveTileIndex"), 0x3c);
                native.SetNativeByte(session.Memory.FieldAddress("wActiveTilePos"), (byte)packed);
                native.AdvanceInteractions(session.Entities.FrameCounter);
                int address = session.Memory.FieldAddress("wNumRupees");
                var actual = session.Entities.Random.CaptureState();
                FailIf(session.Room.Layout[packed] != 0xa0 || session.Save.ReadWramByte(0xc8f0) != native.ReadNativeByte(0xc8f0) ||
                    session.Save.ReadWramByte(address) != native.ReadNativeByte(address) ||
                    actual.Rng1 != native[0xff94] || actual.Rng2 != native[0xff95],
                    $"Rupee tile ${packed:x2} differs from retail payout, RNG or collection bits.");
            }
            session.DebugTravel(4, 0x34);
            session.DebugTravel(4, 0x2e);
            FailIf(session.Room.Layout[0x24] != 0xa0 || session.Room.Layout[0x25] != 0xa0 ||
                session.Room.Layout[0x26] != 0x3c || session.Room.Layout[0x34] != 0x3d,
                "The saved rupee grid must remove exactly the collected tiles on re-entry.");
        }
        finally { root.Free(); }
    }
}
