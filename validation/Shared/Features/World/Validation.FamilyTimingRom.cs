namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePastBipinGiftRom()
    {
        // Ages-only $28:$0a uses the same slot-dispatched family actor as
        // both games' present-era Bipin. Compare the source gift and loop
        // boundaries against native interaction visits, not an edited TAS.
        foreach (bool batched in BothRomHostSchedules)
        {
            InitializeCompletedIntroRoom(3, 0xfc, clearEntities: false);
            var actor = _entities.EntityAdapters<FamilyNpcRoomEntity>().Single(slot => slot.Npc.Record.Id == InteractionId.Bipin);
            int actorSlot = _entities.InteractionSlots.RequireIndex(actor);
            int giftSlot = _entities.InteractionSlots.FindFree();
            int giftAddress = 0xd040 + giftSlot * 0x100;
            _player.WarpTo(new(80, 79)); _player.Face(Vector2I.Up);
            var rom = new DialogueRom(_saveData);
            rom.InitializeGameplay(_currentRoom, _random.CaptureState(), 80, 79);
            rom[0xcc2c] = 0xd0; // wLinkObjectIndex
            rom.AddNpc(actorSlot, InteractionId.Bipin, 0x0a, 80, 64);
            int originalSeeds = _inventory.GashaSeeds;
            int updates = 0, nativeText = 0;
            void Step(int count = 1, bool talk = false)
            {
                string[] buttons = talk ? ["attack"] : [];
                StepGameplayUpdates(count, Vector2.Zero, buttons, buttons, batched, () =>
                {
                    int? opened = rom.AdvanceTalkInteractions(talk ? 1 : 0, talk);
                    // the ROM renderer reuses the text-index bytes after
                    // opening; capture the ID at the actual showText call.
                    if (opened is int textId) nativeText = textId;
                    if (!rom.Active) nativeText = 0;
                    updates++;
                    var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][actorSlot];
                    int originalAddress = 0xd040 + actorSlot * 256;
                    foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2) })
                        FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[originalAddress + offset],
                            $"Past Bipin actual physical {field} differs at update {updates}.");
                    if (rom[originalAddress+4] != 0 && (rom[originalAddress+0x1a]&0x80) != 0)
                        foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=rom[originalAddress+offset],
                                $"Past Bipin actual renderer {field} {value}/{rom[originalAddress+offset]}.");

                    bool roomFlag = (rom[0xc8fc] & OracleSaveData.RoomFlagItem) != 0;
                    var gift = _entities.InteractionSlots.At(giftSlot)?.PresentationNode as GroundTreasurePickup;
                    bool nativeGift = rom[giftAddress] != 0;
                    FailIf((gift is not null) != nativeGift || gift is not null && (int)gift.State != rom[giftAddress + 4] ||
                        _inventory.GashaSeeds != rom[AgesWramAddress.wNumGashaSeeds] ||
                        _saveData.HasRoomFlag(3, 0xfc, OracleSaveData.RoomFlagItem) != roomFlag ||
                        (_dialogue.IsOpen ? _dialogue.SourceTextId : 0) != nativeText,
                        $"Ages past Bipin update {updates}: gift {gift?.State}/ROM {(nativeGift ? rom[giftAddress + 4] : -1)}, " +
                        $"seeds {_inventory.GashaSeeds}/{rom[AgesWramAddress.wNumGashaSeeds]}, TX_{_dialogue.SourceTextId:x4}/TX_{nativeText:x4}, flag {roomFlag}.");
                });
            }
            void Dismiss()
            {
                _dialogue.Close();
                rom[0xcba0] = 0;
            }
            Step(3);
            Step(talk: true);
            FailIf(_dialogue.SourceTextId != 0x4311, "Past Bipin did not open his first TX_4311.");
            Dismiss();
            Step();
            FailIf(_entities.InteractionSlots.At(giftSlot)?.PresentationNode is not GroundTreasurePickup { State: PickupState.Spawning } || _dialogue.IsOpen,
                "giveitem must initialize the later physical slot on the same actor update, without granting early.");
            Step();
            FailIf(_dialogue.SourceTextId != 0x004b || _inventory.GashaSeeds != originalSeeds + 1,
                "The native gift must grant and open TX_004b on its next visit.");
            Step();
            FailIf(_entities.InteractionSlots.At(giftSlot)?.PresentationNode is not GroundTreasurePickup { Held: true },
                "The shared treasure must enter its held state one visit after the grant.");
            // The native reference here deliberately runs only interactions;
            // it does not dispatch Link's held state, so compare through gift
            // presentation and let the full replay cover the Link handoff.
            Dismiss();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateFamilyRefillsRom()
    {
        const byte warrior = 1, stage = 9, oneHeart = 1, fullRefill = 2, injuredHealth = 4;
        const int heartFlag = 0x02, heartFlagOffset = 5, rewardFlag = 0x40;
        const int opening = 0x4a06, thanks = 0x4a07, singleText = 0x0051, refillText = 0x0053, followup = 0x4a08;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, timeout = 80;
        const int up = 0x40, attack = 1, approach = 10;
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = new FrontendValidationRoot();
            AddChild(root);
            try
            {
                EnterGameplayCheckpoint(root, game, batched);
                bool ages = game == OracleGame.Ages;
                byte group = ages ? (byte)2 : (byte)3, room = ages ? (byte)0xea : (byte)0x92;
                int health = ages ? 0xc6aa : 0xc6a2, obtained = ages ? 0xc69f : 0xc697;
                int maturity = ages ? 0xc65f : 0xc65c, familyFlags = ages ? 0xc6e2 : 0xc6dc;
                var save = root._saveData;
                var player = root._scene.Player;
                var inventory = player.Inventory;
                var dialogue = root._scene.Dialogue;
                var app = new ApplicationValidationFixture(root);
                foreach (byte response in new[] { oneHeart, fullRefill })
                foreach (bool fullHealth in new[] { false, true })
                {
                    int initialHealth = fullHealth ? inventory.MaxHealthQuarters : injuredHealth;
                    int amount = response == oneHeart ? 4 : 0x40;
                    string context = $"{game} $35 warrior response ${response:x2}, initial HP {initialHealth}, batched={batched}";
                    save.WriteField("wChildStage", stage);
                    save.WriteField("wNextChildStage", stage);
                    save.WriteField("wChildPersonality", warrior);
                    save.WriteField("wChildStage8Response", response);
                    save.WriteField("wc6e2", 0);
                    save.WriteField("wObtainedTreasureFlags",
                        (byte)(save.ReadField("wObtainedTreasureFlags", heartFlagOffset) & ~heartFlag), heartFlagOffset);
                    inventory.SetScriptedHealth(initialHealth);
                    root._statusBar.SynchronizeHealth();
                    if (ages) root.LoadDebugRoom(group, room);
                    else root._seasonsGameplay!.LoadRoom(room, 0, group: group);
                    // Walk north to the moving warrior in the west half of the house.
                    player.WarpTo(new(58, 95));
                    player.Face(Vector2I.Up);
                    var rooms = root._rooms;
                    var rom = new BraceletRom(rooms.CurrentRoom, player.Position, ObjectDirection.Up, inventory.ActiveRing, game: game);
                    rom.LoadSave(save);
                    rom.InitializeWalkingAnimation();
                    rom[0xcc2d] = group;
                    rom[0xcd00] = 1;
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, room));
                    int update = 0, before = save.GashaMaturity;
                    FailIf(inventory.HealthQuarters != initialHealth || inventory.HasTreasure(TreasureId.HeartRefill),
                        $"{context}: expected starting health and a clear heart refill flag.");
                    Step(approach, up);
                    Step(keys: attack);
                    Text(opening);
                    Text(thanks);
                    Text(response == oneHeart ? singleText : refillText);
                    Text(followup);
                    Step();
                    // giveTreasure credits the entire grant even when HP cannot increase.
                    int expectedHealth = Math.Min(inventory.MaxHealthQuarters, initialHealth + amount);
                    FailIf(inventory.HealthQuarters != expectedHealth ||
                        !inventory.HasTreasure(TreasureId.HeartRefill) || save.GashaMaturity != before + amount ||
                        (save.ReadField("wc6e2") & rewardFlag) == 0,
                        $"{context}: expected {expectedHealth} HP, both reward flags and +{amount} maturity, " +
                        $"got {inventory.HealthQuarters} HP, obtained={inventory.HasTreasure(TreasureId.HeartRefill)}, " +
                        $"family flags ${save.ReadField("wc6e2"):x2}, maturity delta {save.GashaMaturity - before}.");

                    void Step(int count = 1, int keys = 0)
                    {
                        string[] buttons = keys == attack ? ["attack"] : [];
                        app.Step(count, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
                        {
                            rom.UpdateLinkItems(root._entities.FrameCounter, keys, interactions: true);
                            update++;
                            bool flag = (rom.ReadNativeByte(obtained) & heartFlag) != 0;
                            int gasha = rom.ReadNativeByte(maturity) | (rom.ReadNativeByte(maturity + 1) << 8);
                            int text = rom.ReadNativeByte(textActive) == 0 ? 0 : rom.Word(textIndex) - textOffset;
                            FailIf(fullHealth && inventory.HealthQuarters != initialHealth,
                                $"{context} update {update}: full HP changed to {inventory.HealthQuarters}.");
                            FailIf(inventory.HealthQuarters != rom.ReadNativeByte(health) ||
                                inventory.HasTreasure(TreasureId.HeartRefill) != flag || save.GashaMaturity != gasha ||
                                save.ReadField("wc6e2") != rom.ReadNativeByte(familyFlags) ||
                                (dialogue.IsOpen ? dialogue.SourceTextId : 0) != text,
                                $"{context} update {update}: health {inventory.HealthQuarters}/{rom.ReadNativeByte(health)}, " +
                                $"obtained {inventory.HasTreasure(TreasureId.HeartRefill)}/{flag}, maturity {save.GashaMaturity}/{gasha}, " +
                                $"family flags {save.ReadField("wc6e2")}/{rom.ReadNativeByte(familyFlags)}, TX_{dialogue.SourceTextId:x4}/TX_{text:x4}.");
                        });
                    }

                    void Text(int expected)
                    {
                        for (int i = 0; i < timeout && !dialogue.IsOpen; i++) Step();
                        FailIf(!dialogue.IsOpen || dialogue.SourceTextId != expected, $"{context}: expected TX_{expected:x4} at {player.Position}.");
                        // Stage dismissal only. Both interaction scripts own their waits and reward.
                        dialogue.Close();
                        rom.SetNativeByte(textActive, 0);
                    }
                }
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateFamilyTimingRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
        LoadValidationRoom(2, 0xea);
        CompareNaming(this);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            s.DebugTravel(3, 0x92);
            s.Link.WarpTo(new(80, 101));
            var app = new ApplicationValidationFixture(root);
            var rom = new DialogueRom(s.Save);
            rom[0xcc49] = 3;
            rom[0xcc4c] = 0x92;
            rom[0xd00d] = 80;
            rom[0xd00b] = 101;
            rom.AddNpc(2, 0xac, 0, 56, 88);
            int turned = 0;
            for (int tick = 1; tick <= 40; tick++)
            {
                app.Step(1, Vector2.Zero);
                rom.InitializeNpcInteractions();
                var actor = s.Entities.EntityAdapters<RunningBipinRoomEntity>().Single();
                var state = actor.Npc.NativeState!;
                const int at = 0xd340;
                int angle = rom[at + 9];
                if (angle == 8 && turned == 0) turned = tick;
                FailIf(rom[at + 1] != 0x28 || actor.Npc.Position.X != rom[at + 13] ||
                    state[0x49] != angle || state[0x7a] != rom[at + 0x3a],
                    $"Seasons Bipin $28:$00 update {tick}: X {actor.Npc.Position.X}/{rom[at+13]}, angle {state[0x49]}/{angle}, animation {state[0x7a]}/{rom[at+0x3a]}.");
            }
            FailIf(turned == 0 || turned >= 40, "Bipin never moved back to the right after crossing $28.");
            CompareNaming(root);
        }
        finally { root.Free(); }

        static void CompareNaming(GameRoot root)
        {
            var save = root._saveData;
            var memory = root._entities.RuntimeState;
            var app = new ApplicationValidationFixture(root);
            var link = root._scene.Player;
            var text = root._scene.Dialogue;
            var menu = root._gameplaySession!.Menus.KidName;
            link.WarpTo(new(120, 70));
            link.Face(Vector2I.Up);
            app.Step(4, Vector2.Zero);
            var script = root._entities.EntityAdapters<FamilyNpcRoomEntity>()
                .Single(slot => slot.Npc.Record.Id == InteractionId.Blossom).Script!;
            var rom = new DialogueRom(save);
            rom[0xd00d] = 120;
            rom[0xd00b] = 70;
            rom.AddNpc(2, 0x2b, 0, 120, 56);
            for (int i = 0; i < 4; i++) rom.InitializeNpcInteractions();
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            rom.AdvanceTalkInteractions(1, talk: true);
            app.Step(1, Vector2.Zero);
            int? opening = rom.AdvanceTalkInteractions(0);
            FailIf(opening != 0x4400 || text.SourceTextId != opening,
                $"{save.Game} Blossom opening TX_{text.SourceTextId:x4}/{opening:x4}.");
            // Dismiss TX_4400 at the same object boundary in both implementations.
            text.Close();
            rom[0xcba0] = 0;
            rom.AdvanceText(0, 0);
            app.Step(1, Vector2.Zero);
            rom.InitializeNpcInteractions();
            FailIf(!menu.IsActive || rom[0xcbcb] != 7 || script.Counter != rom[0xd246],
                $"{save.Game} Blossom menu {menu.IsActive}/{rom[0xcbcb]}, wait {script.Counter}/{rom[0xd246]}.");
            // Probe both sides of fadeinFromWhite. Only the second A may type a letter.
            // Start selects OK, then submits. Mode 2 writes the candidate next update.
            const int menuType = 0xcbcb, counter = 0xd246, kidName = 0xc609;
            const byte attack = 1, start = 8;
            bool confirmed = false, thanked = false;
            for (int tick = 1; tick <= 450; tick++)
            {
                bool choosing = rom.Active && rom[0xcba1] == 1 && rom.State == 2;
                byte keys = tick switch
                {
                    43 or 44 => attack,
                    46 or 47 => start,
                    _ when choosing || rom.Active && rom.State == 5 && tick % 2 == 0 => attack,
                    _ => 0
                };
                string[] buttons = keys == attack ? ["attack"] : keys == start ? ["inventory"] : [];
                app.Step(1, Vector2.Zero, buttons, buttons);
                int? opened = null;
                if (rom[menuType] != 0) rom.AdvanceKidNameMenu(keys);
                else opened = rom.AdvanceTalkInteractions(keys);
                string at = $"{save.Game} Blossom $2b:$00 update {tick}";
                FailIf(menu.IsActive != (rom[menuType] == 7) || script.Counter != rom[counter] ||
                    memory.ReadField("wTextInputResult") != rom[memory.FieldAddress("wTextInputResult")] ||
                    save.ReadField("wKidName") != rom[kidName] || save.ReadField("wKidName", 1) != rom[kidName + 1] ||
                    text.IsOpen != rom.Active || opened.HasValue && text.SourceTextId != opened,
                    $"{at}: menu {menu.IsActive}/{rom[menuType]}, wait {script.Counter}/{rom[counter]}, " +
                    $"name {save.ChildName}/${rom[kidName]:x2}, text {text.IsOpen}/{rom.Active} TX_{text.SourceTextId:x4}/{opened:x4}.");
                foreach (string field in new[] { "wChildStatus", "wNextChildStage", "wc6e2" })
                    FailIf(save.ReadField(field) != rom[memory.FieldAddress(field)],
                        $"{at}: {field} ${save.ReadField(field):x2}/${rom[memory.FieldAddress(field)]:x2}.");
                if (opened == 0x4407)
                {
                    FailIf(save.ChildName != "A" || save.ChildNamed || !text.ChoiceActive,
                        $"{at}: expected the pending name A in TX_4407.");
                    confirmed = true;
                }
                if (opened == 0x4408)
                {
                    thanked = true;
                    break;
                }
            }
            FailIf(!confirmed || !thanked || !save.ChildNamed,
                $"{save.Game}: Blossom did not complete TX_4407 -> TX_4408.");
        }
    }
}
