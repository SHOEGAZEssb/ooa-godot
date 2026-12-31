namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateBusinessScrubBushAllocationRom()
    {
        InitializeCompletedIntroRoom(0, 0x60);
        var seasons = StartSeasonsAfterImpa(false);
        try
        {
            seasons._saveData.WriteField("wEssencesObtained", 15);
            seasons._saveData.WriteField("wMooshState", 0x80);
            foreach (bool full in new[] { true, false })
            {
                Replay(this, OracleGame.Ages, full);
                Replay(seasons, OracleGame.Seasons, full);
            }
        }
        finally { seasons.Free(); }

        void Replay(GameRoot root, OracleGame game, bool full)
        {
            bool ages = game == OracleGame.Ages;
            string at = $"{game} INTERAC $ce:$80 full={full}";
            var entities = root._entities;
            var app = new ApplicationValidationFixture(root);
            var start = ages ? new Vector2(24, 68) : new Vector2(56, 74);
            // Ages places only the merchant. Seasons reserves two later slots for $5f and $71.
            int parent = (ages ? 15 : 13) - (full ? 0 : 1);
            int page = 0xd000 + parent * 256;
            int[] aliases = [0xc040, 0xc041, 0xc058, 0xc04b, 0xc04d, 0xc04f];
            var writes = new List<(int Address, byte Value)>();
            BraceletRom rom = null!;
            void Stage(int group, OracleRoomData room)
            {
                rom = new BraceletRom(room, start, ages ? 0 : 2, 0xff, game: game);
                rom.LoadSave(root._saveData);
                rom.SetNativeByte(ages ? 0xcc2d : 0xcc49, (byte)(ages ? 1 : 0));
                rom.SetNativeByte(0xcd00, 1);
                rom.InitializeWalkingAnimation();
                foreach (int address in aliases) rom.SetNativeByte(address, 0xa5);
                // fixed-duration $9f fillers expire on the visit after the allocation.
                for (int slot = 2; slot < parent; slot++)
                {
                    entities.TryCreateInteractionEntity(new ExclamationMarkSpawn(new(8, 8), Duration: 1, PlaySound: false));
                    int filler = 0xd000 + slot * 256;
                    rom[filler + 0x40] = 1;
                    rom[filler + 0x41] = 0x9f;
                    rom[filler + 0x46] = 1;
                    rom[filler + 0x4b] = rom[filler + 0x4d] = 8;
                }
                rom.ParseObjectAddress(ages ? 0x6108 : 0x699b);
                FailIf(rom[page + 0x41] != 0xce || (rom[0xdf40] != 0) != full, $"{at} ROM placement differs.");
                rom.AdvanceInteractions(1);
                byte[] expected = full ? [0xce, 0x80, (byte)(page >> 8), rom[page + 0x4b], rom[page + 0x4d], 0] :
                    [0xa5, 0xa5, 0xa5, 0xa5, 0xa5, 0xa5];
                FailIf(!aliases.Select(rom.ReadNativeByte).SequenceEqual(expected),
                    $"{at} ROM echo writes {Convert.ToHexString(aliases.Select(rom.ReadNativeByte).ToArray())}.");
            }
            void Observe(int address, byte value)
            {
                FailIf(root._sound.Driver.ReadState(address) != value, $"{at} sound driver missed ${address:x4}.");
                writes.Add((address, value));
            }
            entities.NativeSoundAllocationAliasWritten += Observe;
            try
            {
                entities.RoomInitializing += Stage;
                try
                {
                    if (ages) LoadValidationRoom(1, 0x81);
                    else root._seasonsGameplay!.LoadRoom(0x2f, 0);
                }
                finally { entities.RoomInitializing -= Stage; }
                root._scene.Player.WarpTo(start);
                root._scene.Player.Face(ages ? Vector2I.Up : Vector2I.Down);
                app.Step(1, Vector2.Zero);
                var scrub = entities.EntityAdapters<BusinessScrubRoomEntity>().Single();
                var tile = entities.ActiveRoom.GetTerrainInfo(scrub.Npc.Position);
                int position = ages ? 0x31 : 0x53;
                FailIf(entities.InteractionSlots.RequireIndex(scrub) != parent || rom[page + 0x44] != 1 ||
                    !scrub.Npc.ScriptButtonSensitive || tile.Tile != rom[0xcf00 + position] || tile.Collision != rom[0xce00 + position],
                    $"{at} parent admission, talk target or solid floor changed.");
                void CheckChild()
                {
                    var physical = TasObjectSlots.Capture(root._gameplaySession!, root._scene.Player, true).Slots["interaction"];
                    foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                        FailIf(!physical[parent].fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[page+0x40+offset],
                            $"{at} merchant physical {field} differs.");
                    var bush = scrub.BushSlot?.Bush;
                    bool native = rom[0xdf40] != 0 && rom[0xdf41] == 0xce && rom[0xdf42] == 0x80;
                    if (native)
                        foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("var18",0x18) })
                            FailIf(!physical[15].fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[0xdf40+offset],
                                $"{at} bush physical {field} differs.");
                    if (native && rom[0xdf44] != 0 && (rom[0xdf5a]&0x80) != 0)
                        foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c) })
                            FailIf(!physical[15].fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[0xdf40+offset],
                                $"{at} bush rendered {field} differs.");
                    FailIf(native == full || (scrub.BushSlot != null) != native || (bush != null) != native ||
                        native && (entities.InteractionSlots.Resolve(15) != scrub.BushSlot || !bush!.Visible) ||
                        entities.EntityAdapters<BusinessScrubBushRoomEntity>().Count() != (native ? 1 : 0) ||
                        !writes.SequenceEqual(full ? aliases.Select(address => (address, rom.ReadNativeByte(address))) : []),
                        $"{at} child, sprite or sound RAM writes differ.");
                }
                CheckChild();
                for (int tick = 2; tick <= 4; tick++)
                {
                    bool talk = tick == 4;
                    string[] keys = talk ? ["attack"] : [];
                    app.Step(1, Vector2.Zero, keys, keys);
                    rom.UpdateLinkItems(tick, talk ? 1 : 0, interactions: true);
                    CheckChild();
                    FailIf(!entities.InteractionSlotAvailable || rom[0xd240] != 0 ||
                        scrub.Talking != (rom[page + 0x44] == 2) || scrub.Talking != talk ||
                        talk && root._scene.Dialogue.SourceTextId != rom.Word(0xcba2) - 0x400,
                        $"{at} update {tick} must allow talking after the filler slots open.");
                }
                root._scene.Dialogue.Close();
                app.Step(1, Vector2.Zero);
                if (!full && scrub.BushSlot is { } bushOwner)
                {
                    rom[0xcba0]=0;
                    rom.UpdateLinkItems(5,0,interactions:true);
                    const int childAddress=0xdf40;
                    var session=root._gameplaySession!;
                    var rooms=session.Rooms;
                    var child=bushOwner.Bush;
                    var initialFlags=rom[childAddress+0x1a];
                    FailIf(child.NativeDrawFlags!=initialFlags,at+": source bush must retain actual draw flags before scrolling.");
                    var destination=rooms.Load(rooms.ActiveGroup,rooms.CurrentRoom.Id);
                    entities.BeginScreenTransition(rooms.ActiveGroup,destination,Vector2.Right*destination.Width,root._scene.Player);
                    try
                    {
                        entities.SetScreenTransitionOffsets(new(-512,0),Vector2.Zero);
                        var expected=NativeScrollDrawFlags(game,0x82,initialFlags,
                            new Vector2(rom[childAddress+0x0d],rom[childAddress+0x0b]),
                            -entities.ToScreen(child.TransitionDrawOffset),childAddress);
                        entities.ApplyNativeScrollDrawBoundary();
                        var physical=TasObjectSlots.Capture(session,root._scene.Player,true).Slots["interaction"][15];
                        FailIf(expected!=0 || child.Visible || child.NativeDrawFlags!=expected ||
                            !physical.fields.TryGetValue("visible_flags",out var flags) || Convert.ToInt32(flags)!=expected,
                            at+": outgoing bush must clear its own native visible byte without retiring physical allocation.");
                    }
                    finally { entities.FinishScreenTransition(); }
                }
            }
            finally { entities.NativeSoundAllocationAliasWritten -= Observe; }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsShieldScrubPlacementsRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var world = s.Entities;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.EquipA(0);
            s.Inventory.EquipB(0);
            foreach (var (group, room, subid) in new[] { (0, 0x80, 0), (5, 0xd1, 3) })
            {
                s.LoadRoom(room, 0, group: group);
                var scrub = world.EntityAdapters<BusinessScrubRoomEntity>().Single();
                FailIf(scrub.Npc.Record.SubId != subid || !scrub.NativeInitializationPending,
                    $"Seasons ${group}:${room:x2}: source shield merchant must allocate before its first visit.");
                var start = group == 0 ? new Vector2(28464, 8240) / 256 : scrub.Npc.Position + new Vector2(-9, 8);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                s.Transitions.ResetCamera();
                var rom = new BraceletRom(s.Room, start, ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom[0xcc2d] = (byte)group;
                rom[0xcd00] = 1;
                rom.InitializeWalkingAnimation();
                rom.SetResidentObjectGraphics(1, InteractionGraphicsHeaders.For(s.Rooms.AssetRoot).Get(InteractionId.BusinessScrub, subid));
                rom.GeneratePlacementBuffer();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                int parent = 0xd040 + world.InteractionSlots.RequireIndex(scrub) * 256;
                FailIf(rom[parent + 1] != InteractionId.BusinessScrub || rom[parent + 2] != subid,
                    "The original placement must use the same physical merchant slot.");
                foreach (var enemy in world.EnemySlots.OccupiedSlots().ToArray())
                    world.RetireEntity(enemy.Entity);
                for (int i = 0; i < 16; i++) rom[0xd080 + i * 256] = 0;
                app.Step(1, Vector2.Zero, batched: batched);
                rom.AdvanceInteractions(world.FrameCounter);
                int tilePos = s.Room.GetPackedPosition(scrub.Npc.Position);
                var terrain = s.Room.GetTerrainInfo(scrub.Npc.Position);
                int child = 0xd040 + world.InteractionSlots.RequireIndex(scrub.BushSlot!) * 256;
                FailIf(rom[parent + 4] != 1 || scrub.Offer.EffectiveSubId != rom[parent + 2] ||
                    terrain.Tile != rom[0xcf00 + tilePos] || terrain.Collision != rom[0xce00 + tilePos] ||
                    rom[child + 1] != InteractionId.BusinessScrub || rom[child + 2] != 0x80 ||
                    !scrub.Npc.ScriptButtonSensitive,
                    $"Seasons ${group}:${room:x2}: original merchant, solid tile or bush child differs.");
                if (group == 0)
                {
                    app.Step(1, Vector2.Up, batched: batched);
                    rom.UpdateLinkItems(world.FrameCounter, 0x40, interactions: true);
                    var xy = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
                    FailIf(rom[0xd033] != 0x40 || xy.X >= start.X || xy.Y != start.Y ||
                        s.Link.PrecisePosition != xy,
                        $"Native shield merchant corner slide at {start}: {s.Link.PrecisePosition}/{xy}, walls ${rom[0xd033]:x2}.");
                }
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateBusinessScrubSalesRom()
    {
        InitializeCompletedIntroRoom(1, 0x81, clearEntities: false);
        CompareSale(this, OracleGame.Ages, group: 1, subId: 3, stock: 0xc6af, prompt: 0x4509, price: 30);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            root._seasonsGameplay!.DebugTravel(4, 0x33);
            CompareSale(root, OracleGame.Seasons, group: 4, subId: 9, stock: 0xc6aa, prompt: 0x450d, price: 30);
            root._seasonsGameplay!.DebugTravel(4, 0x63);
            CompareSale(root, OracleGame.Seasons, group: 4, subId: 0x0a, stock: 0xc6b5, prompt: 0x450c, price: 20);
            root._saveData.WriteField("wEssencesObtained", 15);
            root._saveData.WriteField("wMooshState", 0x80);
            root._seasonsGameplay!.LoadRoom(0x2f, 0);
            CompareSale(root, OracleGame.Seasons, group: 0, subId: 6, stock: 0xc6a9, prompt: 0x4502, price: 50);
        }
        finally { root.Free(); }

        static void CompareSale(GameRoot root, OracleGame game, byte group, int subId, int stock, int prompt, int price)
        {
            bool ages = game == OracleGame.Ages;
            bool mtCucco = subId == 6, bombs = subId == 9, seeds = subId == 0x0a;
            var app = new ApplicationValidationFixture(root);
            var inventory = root._inventory;
            var save = root._saveData;
            var text = root._scene.Dialogue;
            var player = root._scene.Player;
            var scrub = root._entities.EntityAdapters<BusinessScrubRoomEntity>().Single();
            inventory.AddRupees(65 - inventory.Rupees);
            if (seeds)
            {
                inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                save.WriteField("wNumEmberSeeds", 0);
            }
            if (bombs)
            {
                inventory.GiveTreasure(TreasureId.Bombs, 1);
                save.WriteField("wMaxBombs", 0x10);
                save.WriteField("wNumBombs", 0);
            }
            save.SetTextSpeed(4);
            text.MessageSpeed = 4;
            var start = mtCucco ? new Vector2(56, 74) : seeds ? new Vector2(104, 36) : new Vector2(24, 68);
            player.WarpTo(start);
            player.Face(mtCucco ? Vector2I.Down : Vector2I.Up);
            var rom = new DialogueRom(save);
            app.Step(3, Vector2.Zero);
            rom[ages ? 0xcc2d : 0xcc49] = group;
            rom[0xd008] = (byte)(mtCucco ? 2 : 0);
            rom[0xd00b] = (byte)start.Y;
            rom[0xd00d] = (byte)start.X;
            rom.AddNpc(1, 0xce, subId, (int)start.X, mtCucco ? 88 : seeds ? 24 : 56);
            rom.InitializeNpcInteractions(); // state 0 creates the bush and registers the A-button target.
            rom.InitializeNpcInteractions(); // state 1 emerges when Link is within $20.
            var sounds = root._sound.AttachPlayRequestAudit();
            int nativeCues = rom.Sounds.Count, tick = 0;
            int wallet = ages ? 0xc6ad : 0xc6a5;
            int Step(bool press = false, bool talk = false)
            {
                string[] buttons = press ? ["attack"] : [];
                app.Step(1, Vector2.Zero, buttons, buttons);
                int? opened = rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
                int active = text.IsOpen ? text.PrintingComplete ? 0x80 : 1 : 0;
                string at = $"{game} INTERAC $ce:${subId:x2} sale update {++tick}";
                FailIf(active != rom[0xcba0] || scrub.Talking != (rom[0xd144] == 2) ||
                    opened.HasValue && text.SourceTextId != opened,
                    $"{at}: textbox ${active:x2}/${rom[0xcba0]:x2}, talking {scrub.Talking}/state {rom[0xd144]}, text {text.SourceTextId:x4}/{opened:x4}.");
                int portCues = sounds.Requests.Count(cue => cue == SoundId.SndGetSeed);
                int romCues = rom.Sounds.Skip(nativeCues).Count(cue => cue == SoundId.SndGetSeed);
                FailIf(save.ReadWramByte(wallet) != rom[wallet] || save.ReadWramByte(wallet + 1) != rom[wallet + 1] ||
                    save.ReadWramByte(stock) != rom[stock] || portCues != romCues,
                    $"{at}: wallet ${save.ReadWramByte(wallet + 1):x2}{save.ReadWramByte(wallet):x2}/${rom.Word(wallet):x4}, " +
                    $"stock ${save.ReadWramByte(stock):x2}/${rom[stock]:x2}, SND_GETSEED requests {portCues}/{romCues}.");
                return opened ?? -1;
            }
            FailIf(Step(true, talk: true) != prompt || text.TextboxFlagsForValidation != 2 || rom[0xcbae] != 2,
                $"{game}: the Scrub must open non-exitable TX_{prompt:x4}.");
            // advance any preceding pages with A, then confirm the default Yes at the option cursor.
            while (tick < 450 && !(rom[0xcba1] == 1 && rom.State == 2))
                Step(rom.State == 5 && tick % 2 == 0);
            FailIf(tick >= 450 || !text.ChoiceCursorVisible, $"{game}: offer did not reach its choice cursor.");
            Step(true);
            FailIf(rom[0xcba0] != 0x80 || rom[0xcba5] != 0 || inventory.Rupees != 65,
                $"{game}: accepting must publish Yes and retain the prompt for the next object update.");
            FailIf(Step() != 0x4505 || inventory.Rupees != 65 - price || rom[stock] != (bombs || seeds ? 0x10 : 1) ||
                rom.Sounds.Skip(nativeCues).Count(cue => cue == SoundId.SndGetSeed) != (bombs || seeds ? 2 : 1),
                $"{game}: the purchase must replace the prompt with TX_4505 and grant the item for {price} rupees.");
            while (rom.Active && tick < 650) Step(tick % 4 == 0);
            FailIf(rom.Active || !scrub.Talking, $"{game}: the merchant must wait for the result textbox to close.");
            Step();
            FailIf(scrub.Talking || rom[0xd171] != 0 || rom[0xcba5] != 0xff ||
                scrub.Npc.CurrentScriptAnimationSource != scrub.Data.Animation(4),
                $"{game}: closing the result must release the merchant in animation $04.");
            text.ShowShopMessage(0x4505, "  Thank you!", DialogueScreenContext.Gameplay(player.Position.Y),
                choice: false, flags: 0x08, position: 1);
            FailIf(!text.IsOpen || text.ChoiceActive || text.TextboxFlagsForValidation != 0x08 || text.SourceTextId != 0x4505,
                $"{game}: positioning an ordinary shop message must retain its flags and open standard text.");
            text.Close();
        }
    }
}
