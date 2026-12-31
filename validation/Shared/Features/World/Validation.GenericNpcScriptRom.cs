namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTradeItemBranchRom()
    {
        LoadValidationRoom(2, 0x3e);
        var hand = _roomEvents.Get<ToiletHandEvent>();
        Compare(OracleGame.Ages, _inventory, hand, hand.Database.Commands, 0x6683,
            new() { [0x6687] = 22, [0x668d] = 25, [0x66ce] = 56 });

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            s.LoadRoom(0xb3, 0, group: 3);
            new ApplicationValidationFixture(root).Step(8, Vector2.Zero);
            var ruul = s.Entities.EntityAdapters<NativeNpcRoomEntity>().Single(n => n.Npc.Record.Id == 0x29);
            Compare(OracleGame.Seasons, s.Inventory, ruul.Script!, new SeasonsTalkNpcDatabase().Program(0x29, 0, 0), 0x504a,
                new() { [0x504e] = 5, [0x5050] = 6, [0x5046] = 2 });
        }
        finally { root.Free(); }

        // execute the actual $c8 in toiletHandScript and mrsRuulScript. Each map
        // associates the ROM's next PC with its row in the imported program.
        static void Compare(OracleGame game, InventoryState inventory, ICutsceneCommandHost host,
            IReadOnlyList<CutsceneCommand> commands, int entry, Dictionary<int, int> nextRows)
        {
            bool ages = game == OracleGame.Ages;
            var branch = commands.OfType<CutsceneTradeItemBranchCommand>().Single();
            foreach (int? held in new int?[] { null, branch.Value - 1, branch.Value, branch.Value + 1 })
            {
                var rom = new LinkCollisionRom(bankedStack: true, game: game);
                inventory.GiveTreasure(TreasureId.TradeItem, held ?? branch.Value);
                if (held is null) inventory.LoseTreasure(TreasureId.TradeItem);
                rom[ages ? 0xc6c0 : 0xc6bc] = (byte)(held ?? branch.Value);
                if (held.HasValue) rom[ages ? 0xc6a2 : 0xc69a] |= 2;
                rom[ages ? 0xffae : 0xffac] = 0x40;
                rom[ages ? 0xffaf : 0xffad] = 0xd2;
                rom.Word(0xd258, entry);
                var runner = new CutsceneCommandRunner(host);
                runner.Start(commands, branch.Source.CommandIndex);
                runner.AdvanceFrame();
                rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: 0xd2);
                int next = rom.Word(0xd258);
                FailIf(!nextRows.TryGetValue(next, out int row) || runner.Instruction != row,
                    $"{game} $c8 with trade item {held?.ToString("x2") ?? "absent"}: ROM PC ${next:x4}, port row {runner.Instruction}.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGenericNpcScriptRom()
    {
        // US symbols: impaScript_waitForRockToBeMoved and fickleLadyScript_text1.
        foreach (var (game, entry, run, generic, text, sensitiveList) in new[]
        {
            (OracleGame.Ages, 0x51f1, 0x2552, 0x45f0, 0x010b, 0xccb3),
            (OracleGame.Seasons, 0x50a8, 0x250c, 0x45d9, 0x1600, 0xccca)
        })
        {
            var rom = new LinkCollisionRom(bankedStack: true, game: game);
            rom[game == OracleGame.Ages ? 0xffae : 0xffac] = 0x40; // hActiveObjectType = interaction
            rom[game == OracleGame.Ages ? 0xffaf : 0xffad] = 0xd2;
            rom[0xd240] = 1;
            rom.Word(0xd258, entry);
            void Tick() => rom.Call(run, bank: 1, objectPage: 0xd2);
            Tick();
            FailIf(rom.Word(0xd258) != generic || rom.Word(0xd272) != text ||
                rom[0xd266] != 0 || rom[sensitiveList] != 0,
                $"{game} $97 must retain TX_{text:x4} and yield before $eb registers the actor.");
            Tick();
            FailIf(rom.Word(0xd258) != generic + 1 || rom.Word(0xd266) != 0x0606 ||
                rom[sensitiveList] != 0xd2 || rom[sensitiveList + 1] != 0x71,
                $"{game} $eb: PC=${rom.Word(0xd258):x4}, hitbox=${rom.Word(0xd266):x4}, A-list=${rom.Word(sensitiveList):x4}.");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Tick();
                FailIf(rom.Word(0xd258) != generic + 1 || rom[0xcba0] != 0,
                    $"{game} $9e must wait for a fresh selected A press.");
                rom[0xd271] = 1;
                Tick();
                FailIf(rom.Word(0xd258) != generic + 3 || rom[0xd271] != 0 || rom[0xcba0] == 0,
                    $"{game} $9e/$9d must consume A and present retained TX_{text:x4} in one update.");
                Tick();
                FailIf(rom.Word(0xd258) != generic + 3, $"{game} active text must hold the script.");
                rom[0xcba0] = 0; // text renderer completion is an input to this interaction-only trace.
                Tick();
                FailIf(rom.Word(0xd258) != generic + 1, $"{game} ROM jump must dispatch the A wait on text release.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateAgesRetainedNpcTextRom()
    {
        var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
        rom[0xffae] = 0x40; rom[0xffaf] = 0xd2; rom[0xd240] = 1;
        void Tick() => rom.Call(0x2552, bank: 1, objectPage: 0xd2);
        void Enter(int expected)
        {
            rom.Word(0xd258, 0x6011); // pastHobo2Script
            for (int i = 0; i < 5 && rom.Word(0xd258) != 0x45f1; i++) Tick();
            FailIf(rom.Word(0xd258) != 0x45f1 || rom.Word(0xd272) != expected,
                $"pastHobo2Script must enter the common A wait with TX_{expected:x4}.");
        }
        Enter(0x1620);
        rom[0xc6d1] |= 8; // GLOBALFLAG_0b after $97 has transferred
        rom[0xd271] = 1;
        Tick();
        FailIf(rom[0xcba0] == 0 || rom.Word(0xd272) != 0x1620,
            "The live ROM conversation must retain TX_1620 when flag $0b changes.");
        rom[0xcba0] = 0;
        Enter(0x1621);
    }

    [Godot.IgnoreMember]
    private void ValidateAgesGenericNpcRegistrationRom()
    {
        _saveData.SetLinkedGame(true);
        foreach (var (group, room, id, variant, entry, visits, text) in new[]
        {
            (2, 0xff, 0x4e, 0, 0x64c8, 2, 0x1c14),
            (2, 0xff, 0x4e, 1, 0x64d3, 2, 0x1c15),
            (2, 0xfd, 0x68, 0, 0x710e, 2, 0x1c13),
            (1, 0x75, 0x58, 0, 0x65f1, 3, 0x1007),
            (1, 0x75, 0x58, 1, 0x65f1, 3, 0x1008)
        })
        {
            _saveData.SetRoomFlag(0, 0xba, OracleSaveData.RoomFlag40, value: id == 0x58 && variant == 1);
            LoadValidationRoom(group, room);
            var slot = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                actor.Npc.Record.Id == id && actor.Npc.Record.Var03 == variant && actor.Npc.Active);
            var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
            rom[0xffae] = 0x40; rom[0xffaf] = 0xd2; rom[0xd240] = 1;
            rom[0xcc01] = 1; rom[0xd243] = (byte)variant; rom[0xd270] = 1; rom[0xd273] = (byte)(text >> 8);
            if (id == 0x58 && variant == 1) rom[0xc7ba] = 0x40;
            rom.Word(0xd258, entry);
            for (int update = 0; update < 3; update++)
            {
                for (int visit = 0; visit < (update == 0 ? visits : 1); visit++)
                    rom.Call(0x2552, bank: 1, objectPage: 0xd2);
                slot.UpdateFrame(new(_player, update, false, null), Array.Empty<RoomEntitySpawn>());
                FailIf(slot.Npc.ScriptButtonSensitive != (rom[0xccb3] == 0xd2),
                    $"Ages ${id:x2} var03=${variant:x2} update {update}: A eligibility differs at ROM PC ${rom.Word(0xd258):x4}.");
            }
            FailIf(!slot.Npc.ScriptButtonSensitive || slot.Npc.TextId != text || rom.Word(0xd272) != text,
                $"Ages ${id:x2} var03=${variant:x2}: expected registration with TX_{text:x4}.");
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                .Slots["interaction"][_entities.InteractionSlot(slot.Npc)].fields;
            FailIf(captured["related_obj2"] is not int genericPointer || genericPointer != rom.Word(0xd258),
                $"Ages ${id:x2} var03=${variant:x2}: native generic conversation script cursor differs.");
            if (slot.Npc.NativeState is not null)
            {
                var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                    .Slots["interaction"][_entities.InteractionSlot(slot.Npc)].fields;
                FailIf(!slot.Npc.NativeScriptCollisionRadiiPublished ||
                    fields["collision_radius_y"] is not int radiusY || radiusY != rom[0xd266] ||
                    fields["collision_radius_x"] is not int radiusX || radiusX != rom[0xd267] ||
                    !slot.Npc.NativeScriptButtonPublished || fields["var31"] is not int button || button != rom[0xd271] ||
                    !slot.Npc.NativeScriptTextIdPublished ||
                    fields["var32"] is not int textLow || textLow != rom[0xd272] ||
                    fields["var33"] is not int textHigh || textHigh != rom[0xd273],
                    $"Ages ${id:x2} var03=${variant:x2}: native script hitbox differs from TAS fields.");
            }
        }
        // The room$1:$48 villager publishes identity/state before its
        // selected progression script has a captured interpreter cursor.
        _saveData.SetLinkedGame(false);
        _saveData.WriteField("wEssencesObtained", 0);
        foreach (var (group, room, id, subid) in new[]
        {
            (1, 0x48, AgesInteractionId.MaleVillager, 6),
            (1, 0x57, AgesInteractionId.FemaleVillager, 5),
            (0, 0x68, AgesInteractionId.MiscMan2, 2),
            (1, 0x58, AgesInteractionId.MiscMan2, 4)
        })
        {
            LoadValidationRoom(group, room);
            var villager = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                actor.Npc.Record.Id == id && actor.Npc.Record.SubId == subid && actor.Npc.Active);
            var nativeVillager = new DialogueRom(_saveData);
            nativeVillager.InitializeGameplay(_currentRoom, _random.CaptureState(), 24, 112);
            int page = _entities.InteractionSlot(villager.Npc);
            int nativeAddress = 0xd040 + page * 256;
            nativeVillager.AddNpc(page, id, subid, villager.Npc.Record.X, villager.Npc.Record.Y);
            for (int visit = 0; visit < 4; visit++)
            {
                villager.UpdateFrame(new(_player, visit, false, null), Array.Empty<RoomEntitySpawn>());
                nativeVillager.AdvanceTalkInteractions(0);
                var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                    .Slots["interaction"][page].fields;
                foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4) })
                    FailIf(!fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != nativeVillager[nativeAddress + offset],
                        $"NPC ${id:x2}:${subid:x2} actual placement {field} {value}/{nativeVillager[nativeAddress + offset]}, visit {visit}.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateNpcTalkArbitrationRom()
    {
        LoadValidationRoom(5, 0xae);
        StepGameplayUpdates(6, Vector2.Zero);
        Compare(OracleGame.Ages, _entities, _player, 0x1b2c, 0x1b41, 0x1b5d, 0xcc2a);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            EnterSeasonsNpcRoom(session, 0, 0x5d);
            new ApplicationValidationFixture(root).Step(6, Vector2.Zero);
            Compare(OracleGame.Seasons, session.Entities, session.Link, 0x1af2, 0x1b07, 0x1b23, 0xcc46);
        }
        finally { root.Free(); }

        void Compare(OracleGame game, RoomEntityManager entities, Player player, int add, int remove, int probe, int keys)
        {
            var actors = entities.EntityAdapters<NpcRoomEntity>()
                .Where(slot => slot.Npc.Active && slot.Npc.ScriptButtonSensitive && slot.Script is not null).Take(2).ToArray();
            FailIf(actors.Length != 2, $"{game}: expected two registered conversations in the normal room.");
            var rom = new LinkCollisionRom(bankedStack: true, game: game);
            int Page(NpcRoomEntity slot) => 0xd0 + entities.InteractionSlot(slot.Npc);
            foreach (var actor in actors)
            {
                actor.Npc.SetScriptButtonSensitive(false);
                int address = Page(actor) << 8;
                rom[address + 0x4b] = 0x40; rom[address + 0x4d] = 0x50;
                rom[address + 0x66] = rom[address + 0x67] = 6;
            }
            // both actors cover Link's probe. Reverse creation order, then
            // free the first entry and reuse that hole while the other survives.
            Register(actors[1]); Register(actors[0]);
            Check(actors[1]);
            actors[1].Npc.SetScriptButtonSensitive(false);
            rom.Call(remove, objectPage: Page(actors[1]), objectOffset: 0x71);
            Check(actors[0]);
            Register(actors[1]);
            Check(actors[1]);
            var firstTarget = entities.FindNpcInteractionTarget(player)!;
            FailIf(!actors[1].Script!.QueueObjectInteraction(firstTarget, player), $"{game}: first selection was rejected.");
            rom.Call(probe); // the first actor still has bit 0 set
            FailIf(rom[(Page(actors[0]) << 8) + 0x71] != 1 ||
                !ReferenceEquals(entities.FindNpcInteractionTarget(player)?.Npc, actors[0].Npc),
                $"{game}: Link must skip a selected target when both hitboxes contain the probe.");

            // fill the table with addresses from another object class: $eb's
            // remove cannot free them. Both interpreters must retry the same PC.
            int list = entities.RuntimeState.FieldAddress("wAButtonSensitiveObjectList");
            int generic = game == OracleGame.Ages ? 0x45f0 : 0x45d9;
            int page = Page(actors[0]);
            rom[game == OracleGame.Ages ? 0xffae : 0xffac] = 0x40;
            rom[game == OracleGame.Ages ? 0xffaf : 0xffad] = (byte)page;
            rom.Word((page << 8) | 0x58, generic);
            var runner = new CutsceneCommandRunner(actors[0].Script!);
            runner.Start(CutsceneCommandCatalog.Load(CutsceneCommandCatalog.GenericNpcPath));
            for (int i = 0; i < 32; i += 2)
            {
                Write(list + i, 0xd4);
                Write(list + i + 1, 0xb1);
            }
            // Ordinary managed NPCs retain the actual A-button latch without
            // binding a NativeInteractionState. Only bound actors can publish
            // its physical WRAM byte to strict TAS capture.
            var npc = actors[0].Npc;
            npc.PressedAButton = rom[(page << 8) | 0x71] = 0x81;
            TickRegistration();
            FailIf(runner.Instruction != 0 || rom.Word((page << 8) | 0x58) != generic ||
                npc.PressedAButton != 0 || rom[(page << 8) | 0x71] != 0,
                $"{game}: a full list must clear the button and hold $eb for retry.");
            FailIf(npc.NativeScriptButtonPublished != (npc.NativeState is not null),
                $"{game}: only a physically bound actor can publish the cleared native button register.");
            Write(list + 8, 0); Write(list + 9, 0);
            TickRegistration();
            FailIf(runner.Instruction != 1 || rom.Word((page << 8) | 0x58) != generic + 1 ||
                entities.RuntimeState.ReadWramByte(list + 8) != page || rom[list + 8] != page ||
                entities.RuntimeState.ReadWramByte(list + 9) != 0x71 || rom[list + 9] != 0x71,
                $"{game}: retry must take the newly free entry and reach $9e in the same update.");
            void Write(int address, byte value)
            {
                entities.RuntimeState.SetWramByte(address, value);
                rom[address] = value;
            }
            void TickRegistration()
            {
                runner.AdvanceFrame();
                rom.Call(game == OracleGame.Ages ? 0x2552 : 0x250c, bank: 1, objectPage: page);
            }

            void Register(NpcRoomEntity slot)
            {
                slot.Npc.SetScriptButtonSensitive(true);
                rom.Call(add, objectPage: Page(slot), objectOffset: 0x71);
            }
            void Check(NpcRoomEntity expected)
            {
                player.WarpTo(new(80, 74)); player.Face(Vector2I.Up);
                foreach (var slot in actors)
                {
                    slot.Npc.Position = new(80, 64);
                    rom[(Page(slot) << 8) + 0x71] = 0;
                }
                rom[0xd00b] = 74; rom[0xd00d] = 80; rom[0xd008] = 0; rom[keys] = 1;
                rom.Call(probe);
                FailIf(rom[(Page(expected) << 8) + 0x71] != 1 ||
                    !ReferenceEquals(entities.FindNpcInteractionTarget(player)?.Npc, expected.Npc),
                    $"{game}: overlapping A probe must select registered page ${Page(expected):x2}.");
            }
        }
    }
}
