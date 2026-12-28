
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSymmetryDungeonEntrance()
    {
        // loadTilesetData.s:getAdjustedRoomGroup uses ROOMFLAG_LAYOUTSWAP,
        // not GLOBALFLAG_TUNI_NUT_PLACED. tuniNutMain.s sets the six village
        // room bits together; a debug state may independently alter one bit.
        _saveData.SetGlobalFlag(AgesGlobalFlag.TuniNutPlaced, false);
        _saveData.SetRoomFlag(0, 0x03, 1, false);
        LoadValidationRoom(0, 0x03);
        byte[] roomFlagsBefore = new byte[0x400];
        _saveData.ReadWramBytes(AgesWramAddress.wGroup0RoomFlags, roomFlagsBefore);
        _inventory.GiveTreasure(TreasureId.Boomerang, 1);
        _inventory.GiveTreasure(TreasureId.Feather, 1);
        for (int seed = 0; seed < 5; seed++)
        {
            _inventory.SelectSatchelSeeds(seed);
            _inventory.SelectShooterSeeds(seed);
            FailIf(_saveData.ReadWramByte(AgesWramAddress.wSatchelSelectedSeeds) != seed ||
                _saveData.ReadWramByte(AgesWramAddress.wShooterSelectedSeeds) != seed,
                "Selected seeds did not use clean US WRAM $c6c4/$c6c5.");
        }
        byte[] roomFlagsAfter = new byte[0x400];
        _saveData.ReadWramBytes(AgesWramAddress.wGroup0RoomFlags, roomFlagsAfter);
        FailIf(!roomFlagsBefore.SequenceEqual(roomFlagsAfter),
            "Inventory acquisition or seed selection corrupted room flags at $c700-$caff.");
        var warps = new WarpDatabase(AgesGameContent.AssetRoot);
        void CheckEntrance(bool restored)
        {
            FailIf(_currentRoom.TilesetId != (restored ? 0x07 : 0x06),
                "Symmetry $0:$03 selected the wrong restoration tileset.");
            for (int x = 4; x <= 5; x++)
            {
                byte tile = _currentRoom.Layout[30 + x];
                FailIf(tile != (restored ? 0xee + x - 4 : 0xfe),
                    $"Symmetry $0:$03 entrance ${0x30 + x:x2} has tile ${tile:x2}.");
                bool warp = TryGetResolvedTileWarp(warps,0, _currentRoom, 0x30 + x, tile, out _);
                FailIf(warp != restored || (!restored &&
                    !_currentRoom.IsSolid(new Vector2(x * 16 + 8, 3 * 16 + 8))),
                    "Unrestored Symmetry dungeon entrance must be solid and reject warping.");
            }
        }
        CheckEntrance(false);
        StepRoomEventFrames(180);
        FailIf(_saveData.HasRoomFlag(0, 0x03, 1),
            "Symmetry $0:$03 room events unexpectedly restored the dungeon entrance.");
        CheckEntrance(false);

        _saveData.SetRoomFlag(0, 0x03, 1);
        LoadValidationRoom(0, 0x03);
        CheckEntrance(true);

        // revisiting the cached ruined room after a debug flag correction
        // must restore its original lava tiles, collision and warp gate.
        _saveData.SetRoomFlag(0, 0x03, 1, false);
        LoadValidationRoom(0, 0x03);
        CheckEntrance(false);
        GD.Print("Validated Symmetry $0:$03 dungeon entrance restoration, collision, warp gating and cached reload.");
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryItemBranchesRom()
    {
        // $bf:$0c allocates with the placement stream even when the Tuni Nut
        // is not restored. The preceding volcano producer must not reuse it.
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.TuniNutPlaced, false);
        LoadValidationRoom(1, 3);
        var pending = _entities.EntityAdapters<SymmetryRoomEntity>().Single(actor => actor.Npc.Record.SubId == 0x0c);
        int pendingSlot = _entities.InteractionSlots.RequireIndex(pending);
        int pendingAt = 0xd040 + pendingSlot * 256;
        FailIf(!pending.NativeInitializationPending || _runtimeState.ReadWramByte(pendingAt + 1) != 0xbf,
            "Unrestored Symmetry NPC must occupy the original slot before its first graphics visit.");
        var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 80, 72);
        foreach (var entry in _entities.InteractionSlots.OccupiedSlots())
        {
            int at = 0xd040 + entry.Index * 256;
            for (int field = 0; field < 0x40; field++) native[at + field] = _runtimeState.ReadWramByte(at + field);
        }
        _runtimeState.SetWramByte(AgesWramAddress.wScrollMode, 8); native[0xcd00] = 8;
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        native.AdvanceInteractions(_entities.FrameCounter);
        var eruption = _entities.EntityAdapters<VolcanoEruptionRoomEntity>().Single();
        int childAt = NativeAdmissionChildren(native, 0xb2, 1).Single();
        FailIf(!pending.Finished || native[pendingAt] != 0 ||
            _entities.InteractionSlots.RequireIndex(eruption) != (childAt >> 8) - 0xd0,
            "The rejected Symmetry actor must retire after the original volcano child allocation.");

        foreach (var (treasure, parameter) in new (int Treasure, int? Parameter)[]
        {
            (TreasureId.TuniNut, null), (TreasureId.TuniNut, 0),
            (TreasureId.RingBox, null), (TreasureId.RingBox, 1), (TreasureId.RingBox, 2)
        })
        {
            ReinitializeGameplayForValidation();
            bool ringBox = treasure == TreasureId.RingBox;
            bool owned = parameter.HasValue;
            _inventory.LoseTreasure(treasure);
            if (parameter is int value) _inventory.GiveTreasure(treasure, value);
            int level = parameter.GetValueOrDefault();
            FailIf(ringBox && (_inventory.RingBoxLevel != level || _inventory.HasTreasure(treasure) != owned),
                $"Symmetry $5:$f6 expected starting Ring Box level {level}, got {_inventory.RingBoxLevel}.");
            LoadValidationRoom(ringBox ? 5 : 3, ringBox ? 0xf6 : 0x6e);
            var actor = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0xbf && n.Record.SubId == (ringBox ? 8 : 6));
            var quest = _roomEvents.Get<SymmetryEvent>();
            var commands = quest.Database.Commands;
            string binding = ringBox ? "Treasure:TREASURE_RING_BOX" : "Treasure:TREASURE_TUNI_NUT";
            var branch = commands.OfType<CutsceneMemoryBranchCommand>().Single(c => c.Binding == binding);
            var runner = new CutsceneCommandRunner(new SymmetryScriptHost(quest, actor));
            runner.Start(commands, branch.Source.CommandIndex);

            var rom = new DialogueRom(_saveData);
            rom.AddNpc(1, 0xbf, actor.Record.SubId, (int)actor.Position.X, (int)actor.Position.Y);
            rom.InitializeNpcInteractions(); // install the script, then let loadscript copy the helper to wBigBuffer.
            rom.InitializeNpcInteractions();
            // start both interpreters on the actual item check. Limit the search to this
            // helper: loadscript copies 256 bytes, including bytes from the next script.
            const int buffer = 0xc300;
            int pc = Enumerable.Range(buffer, ringBox ? 0x96 : 0x51).Single(p => rom[p] == 0xdf && rom[p + 1] == treasure);
            rom[0xd158] = (byte)pc;
            rom[0xd159] = (byte)(pc >> 8);
            int textId = ringBox ? (owned ? 0x2d28 : 0x2d2a) : (owned ? 0x2d01 : 0x2d00);
            string message = DialogueBox.PlainText(commands.OfType<CutsceneShowTextCommand>().First(c => c.TextId == textId).Message);
            for (int visit = 1; visit <= 2; visit++)
            {
                int? opened = rom.AdvanceTalkInteractions(0);
                runner.AdvanceFrame();
                // the sister opens text. The brother's rungenericnpclowindex loads
                // text and transfers to genericNpcScript for a later conversation.
                bool selected = ringBox ? _dialogue.IsOpen : actor.TextId == textId;
                bool nativeSelected = ringBox ? opened == textId : rom.Word(0xd158) == 0x45f0 && rom.Word(0xd172) == textId;
                FailIf(nativeSelected != (visit == 2) || selected != nativeSelected ||
                    ringBox && selected && _dialogue.CurrentMessage != message,
                    $"Symmetry $bf:${actor.Record.SubId:x2}, item ${treasure:x2} owned={owned}, visit {visit}: " +
                    $"expected TX_{textId:x4} on visit 2, port={selected}, ROM={nativeSelected} (PC ${rom.Word(0xd158):x4}).");
            }
            if (!ringBox) continue;

            // Supply textbox dismissal to both scripts. Only the owned branch opens
            // TX_2d29 before @determineLevelToGive writes the capacity and calls giveitem.
            const int handBack = 0x2d29, boxReward = 0x0034, number = AgesWramAddress.wTextNumberSubstitution;
            const byte unwritten = 0xff;
            const int promptLimit = 180;
            for (int offset = 0; offset < 2; offset++)
            {
                rom[number + offset] = unwritten;
                _runtimeState.SetWramByte(number + offset, unwritten);
            }
            _dialogue.Close();
            rom[AgesWramAddress.wTextIsActive] = 0;
            bool awaitingHandBack = owned;
            bool rewarded = false;
            for (int update = 1; update <= promptLimit; update++)
            {
                int? opened = rom.AdvanceTalkInteractions(0);
                runner.AdvanceFrame();
                _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
                string at = $"Symmetry $5:$f6 $bf:$08 Ring Box level {level}, update {update}";
                int low = _runtimeState.ReadWramByte(number);
                int high = _runtimeState.ReadWramByte(number + 1);
                FailIf(low != rom[number] || high != rom[number + 1],
                    $"{at} wTextNumberSubstitution port ${low:x2} ${high:x2}, ROM ${rom[number]:x2} ${rom[number + 1]:x2}.");
                FailIf(_dialogue.IsOpen != opened.HasValue,
                    $"{at} port dialogue={_dialogue.IsOpen}, ROM TX_{opened:x4} (PC ${rom.Word(0xd158):x4}).");
                if (opened is null) continue;
                if (awaitingHandBack)
                {
                    var prompt = commands.OfType<CutsceneShowTextCommand>().First(c => c.TextId == handBack);
                    FailIf(opened != handBack || _dialogue.CurrentMessage != DialogueBox.PlainText(prompt.Message),
                        $"{at} expected TX_{handBack:x4}, ROM TX_{opened:x4}, port '{_dialogue.CurrentMessage}'.");
                    awaitingHandBack = false;
                    _dialogue.Close();
                    rom[AgesWramAddress.wTextIsActive] = 0;
                    continue;
                }
                FailIf(opened != boxReward || _dialogue.SourceTextId != opened || low == unwritten || high == unwritten,
                    $"{at} expected TX_{boxReward:x4} with both capacity bytes written, got TX_{_dialogue.SourceTextId:x4}/TX_{opened:x4} and ${low:x2} ${high:x2}.");
                rewarded = true;
                break;
            }
            FailIf(!rewarded, $"Symmetry $5:$f6 Ring Box level {level} never reached TX_{boxReward:x4}.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryFidelity()
    {
        var commands = _roomEvents.Get<SymmetryEvent>().Database.Commands;
        var jumps = commands.OfType<CutsceneBranchYieldCommand>().ToArray();
        FailIf(jumps.Length == 0 || jumps.Any(j => !j.Source.Label.StartsWith("symmetryNpcSubid", StringComparison.Ordinal)),
            "Symmetry helper scripts lost their wBigBuffer jump classification.");
        var runner = new CutsceneCommandRunner(new ValidationSymmetryBranchHost());
        // all imported branches are classified above. Check the interpreter's
        // yield once: relocation replaces every original target with the same
        // default-deny native command, so repeating it adds no path coverage.
        var branchSource = jumps[0].Source with { CommandIndex = 0 };
        var targetSource = jumps[0].Source with { CommandIndex = 1, Opcode = "native" };
        runner.Start(new CutsceneCommand[] {
            new CutsceneBranchYieldCommand(branchSource, 1),
            new CutsceneNativeCommand(targetSource, "MustWaitForNextUpdate") });
        runner.AdvanceFrame();
        FailIf(runner.Instruction != 1 || !runner.Active,
            $"{branchSource} did not yield at its relocated target.");

        var quest = _roomEvents.Get<SymmetryEvent>();
        _saveData.SetGlobalFlag(quest.Database.Constant("placed-flag"), false);
        _saveData.SetGlobalFlag(quest.Database.Constant("finished-flag"), false);
        _inventory.GiveTreasure(TreasureId.TuniNut, 2);
        _inventory.GiveTreasure(TreasureId.Feather, 1);
        LoadValidationRoom(5, 0xf6);
        _player.WarpTo(new Vector2(0x78, 0x30), recordSafe: false);
        var nut = _entities.EntityAdapters<TuniNutRoomEntity>().Single();
        _player.AdvanceTopDownAirUpdateForValidation(startJump: true);
        FailIf(!_player.TopDownAirborne || !_player.AcceptsGroundInteractionContact,
            "Ground interaction rejected the low beginning of an ordinary Feather arc.");
        for (int i = 0; i < 20 && _player.TopDownAirZ >= -7; i++) _player.AdvanceTopDownAirUpdateForValidation();
        FailIf(_player.AcceptsGroundInteractionContact, "Ground interaction accepted Link above the source seven-unit Z range.");
        StepRoomEventFrames(1);
        FailIf(nut.State != 1, "Tuni Nut triggered while Link was above its collision height.");
        for (int i = 0; i < 90 && _player.TopDownAirZ < -7; i++) _player.AdvanceTopDownAirUpdateForValidation();
        FailIf(!_player.TopDownAirborne || !_player.AcceptsGroundInteractionContact,
            "Ground interaction did not accept Link's descending low Feather arc.");
        var seed = _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(new Vector2(32, 96), Vector2I.Up,
            new SeedSatchelDatabase(AgesGameContent.AssetRoot).Scent, 5));
        var beam = _entities.Spawn<SwordBeamEffect>(new SwordBeamSpawn(new Vector2(32, 96), ObjectDirection.Up));
        var bomb = _entities.Spawn<BombEffect>(new BombSpawn(_player, new BombDatabase(AgesGameContent.AssetRoot).Data, 5, _ => { }));
        StepRoomEventFrames(1);
        FailIf(nut.State != 3 || nut.Counter != 60 || _player.TopDownAirborne ||
            _entities.Entities<EmberSeedEffect>().Contains(seed) || _entities.Entities<SwordBeamEffect>().Contains(beam) ||
            _entities.Entities<BombEffect>().Contains(bomb),
            "Tuni Nut did not clear physical Item slots and ground low airborne Link before starting its placement.");
        LoadValidationRoom(0, 0x22);
        FailIf(quest.BlocksGameplay || _player.CutsceneControlled, "Cancelling audited Tuni Nut placement retained input control.");
        GD.Print("Validated Symmetry copied-script jump yield, low airborne trigger height, physical item cleanup, and cancellation.");
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetrySecrets()
    {
        var quest = _roomEvents.Get<SymmetryEvent>();
        var commands = quest.Database.Commands;
        _saveData.SetGlobalFlag(quest.Database.Constant("finished-flag"));
        _saveData.SetGlobalFlag(quest.Database.Constant("placed-flag"));
        void Enter()
        {
            LoadValidationRoom(5, 0xf6);
            _player.WarpTo(new Vector2(0x58, 0x68), recordSafe: false);
            StepRoomEventFrames(8);
        }
        void AwaitText(int text)
        {
            for (int i = 0; i < 180 && !_dialogue.IsOpen; i++) StepRoomEventFrames(1);
            string message = commands.OfType<CutsceneShowTextCommand>().First(c => c.TextId == text).Message;
            if (text == 0x2d2b) message = message.Replace("\\secret1", new LinkedGameNpcDatabase(AgesGameContent.AssetRoot).GenerateSecret(0x19, _saveData), StringComparison.Ordinal);
            FailIf(!_dialogue.IsOpen || _dialogue.CurrentMessage != DialogueBox.PlainText(message),
                $"Symmetry secret expected TX_{text:x4}, got '{_dialogue.CurrentMessage}'.");
        }
        void Talk(int text)
        {
            StepRoomEventFrames(8);
            var npc = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0xbf && n.Record.SubId == 8);
            FailIf(!quest.TryInteractNpc(npc), "Postgame symmetry sister $bf:$08 did not accept A.");
            AwaitText(text);
        }
        foreach (int level in new[] { 0, 1, 2, 3 })
        {
            ReinitializeGameplayForValidation();
            quest = _roomEvents.Get<SymmetryEvent>();
            _saveData.SetGlobalFlag(quest.Database.Constant("finished-flag"));
            _saveData.SetGlobalFlag(quest.Database.Constant("placed-flag"));
            _saveData.SetGlobalFlag(GlobalFlag.BeganSymmetrySecret, false);
            _saveData.SetGlobalFlag(GlobalFlag.DoneSymmetrySecret, false);
            _saveData.SetRoomFlag(5, 0xf6, 0x20, false);
            _inventory.LoseTreasure(TreasureId.RingBox);
            if (level != 0) _inventory.GiveTreasure(_treasures.GetObject($"TREASURE_OBJECT_RING_BOX_{level - 1:x2}"));
            Enter();
            Talk(0x2d24);
            _dialogue.SubmitChoiceForValidation(1);
            StepRoomEventFrames(30);
            FailIf(_dialogue.IsOpen || !quest.BlocksGameplay, "Symmetry secret refusal omitted its exact wait 30 boundary.");
            AwaitText(0x2d25);
            _dialogue.Close();
            StepRoomEventFrames(8);
            FailIf(quest.BlocksGameplay || _saveData.HasGlobalFlag(GlobalFlag.BeganSymmetrySecret), "Symmetry refusal retained control or began the secret.");
            int opened = 0;
            quest.OpenSecretMenu = (index, complete) =>
            {
                FailIf(index != 0x09, "Symmetry sister requested a secret other than SYMMETRY_SECRET $09.");
                opened++;
                complete(false);
                return true;
            };
            Talk(0x2d24);
            _dialogue.SubmitChoiceForValidation(0);
            AwaitText(0x2d27);
            FailIf(opened != 1 || _saveData.HasGlobalFlag(GlobalFlag.BeganSymmetrySecret) || _saveData.HasGlobalFlag(GlobalFlag.DoneSymmetrySecret),
                "Invalid symmetry secret advanced completion flags.");
            _dialogue.Close();
            quest.OpenSecretMenu = (index, complete) => { opened++; complete(true); return true; };
            Talk(0x2d24);
            _dialogue.SubmitChoiceForValidation(0);
            AwaitText(0x2d26);
            FailIf(!_saveData.HasGlobalFlag(GlobalFlag.BeganSymmetrySecret) || _saveData.HasGlobalFlag(GlobalFlag.DoneSymmetrySecret),
                "Valid symmetry secret did not set BEGAN $6d before the reward.");
            _dialogue.Close();
            AwaitText(level == 0 ? 0x2d2a : 0x2d28);
            _dialogue.Close();
            if (level != 0) { AwaitText(0x2d29); _dialogue.Close(); }
            for (int i = 0; i < 180 && !_dialogue.IsOpen; i++) StepRoomEventFrames(1);
            FailIf(!_dialogue.IsOpen || _inventory.RingBoxLevel != (level <= 1 ? 2 : 3),
                $"Symmetry secret gave ring-box level ${_inventory.RingBoxLevel:x2} for starting level ${level:x2}; dialogue='{_dialogue.CurrentMessage}'.");
            _dialogue.Close();
            AwaitText(0x2d2b);
            FailIf(!_saveData.HasGlobalFlag(GlobalFlag.DoneSymmetrySecret) || !_saveData.HasRoomFlag(5, 0xf6, 0x20) || opened != 2,
                "Symmetry reward did not persist DONE $77 and room item flag $20.");
            _dialogue.Close();
            Enter();
            Talk(0x2d2b);
            FailIf(opened != 2, "Completed symmetry secret reopened MENU_SECRET on re-entry.");
            _dialogue.Close();
        }
        _saveData.SetGlobalFlag(GlobalFlag.DoneSymmetrySecret, false);
        Enter();
        Action<bool>? pending = null;
        quest.OpenSecretMenu = (_, complete) => { pending = complete; return true; };
        Talk(0x2d24);
        _dialogue.SubmitChoiceForValidation(0);
        for (int i = 0; i < 60 && pending is null; i++) StepRoomEventFrames(1);
        FailIf(pending is null || !quest.BlocksGameplay, "Symmetry secret did not retain its input lease while MENU_SECRET owns the prompt.");
        LoadValidationRoom(0, 0x22);
        pending!(true);
        FailIf(quest.HasState || quest.BlocksGameplay || _player.CutsceneControlled,
            "Cancelling Symmetry during secret entry retained an actor or input lease.");
    }

    [Godot.IgnoreMember]
    private void ValidateTuniNutPlacement()
    {
        // include Link/warp eligibility before sampling interaction admission.
        void StepRoomEventFrames(int frames) => StepGameplayUpdates(frames, Vector2.Zero);
        var quest = _roomEvents.Get<SymmetryEvent>();
        int placedFlag = quest.Database.Constant("placed-flag");
        _saveData.SetGlobalFlag(placedFlag, false);
        _saveData.SetGlobalFlag(quest.Database.Constant("finished-flag"), false);
        _inventory.GiveTreasure(TreasureId.TuniNut, 2);
        LoadValidationRoom(5, 0xf6);
        _player.WarpTo(new Vector2(0x7b, 0x48), recordSafe: false);
        var nut = _entities.EntityAdapters<TuniNutRoomEntity>().Single();
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(nut.State != 1 || nut.Visible, "Room $5:$f6 did not initialize the repaired Tuni Nut $b1:$00 as an invisible trigger.");
        FailIf(_collision.Collides(_player.Position), "Tuni Nut approach must start on actual room floor.");
        for(int update=0;nut.State==1&&update<40;update++)
            StepGameplayUpdates(1,Vector2.Up,["move_up"],["move_up"]);
        FailIf(_collision.Collides(_player.Position), "Tuni Nut approach crossed solid room geometry.");
        FailIf(nut.State != 2 || nut.Counter != 3 || _runtimeState.ReadField("wDisabledObjects") != 0x01 ||
            _runtimeState.ReadField("wMenuDisabled") != 0x01,
            "Tuni Nut did not latch Link's three-pixel centering distance.");
        StepRoomEventFrames(2);
        // tuniNut_state1 requests state0b. Request consumption precedes the
        // movement update; its three-count parent moves twice before zero.
        FailIf(nut.State != 2 || _player.Position.X != 0x7a,
            $"Tuni Nut centering did not move Link one pixel per update (allowed={_entities.InitializedInteractionUpdatesAllowed}, text={_dialogue.IsOpen}, mask={_runtimeState.ReadWramByte(0xcc8a):x2}, scroll={_runtimeState.ReadWramByte(0xcd00):x2}, state={nut.State}, counter={nut.Counter}, XY={_player.Position}, transition={IsTransitioning}/{_entities.ScreenTransitionActive}/{_transitions.AwaitingLinkWarpState}, initializedFreeze={_entities.InitializedObjectsDisabledSource()}, accumulator={SomariaPrivate<double>(_entities,"_enemyFrameAccumulator")}).");
        StepRoomEventFrames(1);
        FailIf(nut.State != 3 || nut.Counter != 60 || _player.Position.X != 0x79 || !nut.Visible,
            "Tuni Nut centering did not begin the 60-update rise wait on its zero update.");
        StepRoomEventFrames(59);
        FailIf(nut.Substate != 0 || nut.Counter != 1 || nut.Height != 0, "Tuni Nut rose before its 60-update wait expired.");
        StepRoomEventFrames(1);
        FailIf(nut.Substate != 1 || nut.Counter != 16, "Tuni Nut did not initialize its 16 even-frame rise updates.");
        // tuniNut_state3 substate1 decrements only on even global frames.
        int riseUpdates = (_entities.FrameCounter & 1) == 0 ? 32 : 31;
        StepRoomEventFrames(riseUpdates);
        FailIf(nut.Substate != 2 || nut.Height != -0x1000 || nut.Position.Y != 0x28,
            "Tuni Nut rise did not use the global frame parity or preserve logical Y.");
        StepRoomEventFrames(1);
        FailIf(nut.Position.Y != 0x27 || nut.ZIndex != 12,
            "Tuni Nut did not render the high byte of its $40-speed movement at source priority $c0.");
        StepRoomEventFrames(63);
        FailIf(nut.Substate != 2 || nut.Position.Y != 0x18, "Tuni Nut north movement must retain Y=$18 until it crosses below the target.");
        StepRoomEventFrames(1);
        FailIf(nut.Substate != 3 || nut.Position.Y != 0x18, "Tuni Nut did not center on the pedestal after crossing Y=$18.");
        int z = -0x1000, speed = 0, falling = 0;
        do { z += speed; if (z < 0) speed += 0x20; falling++; } while (z < 0);
        StepRoomEventFrames(falling - 1);
        FailIf(nut.Substate != 3, "Tuni Nut landed early.");
        StepRoomEventFrames(1);
        FailIf(nut.Substate != 4 || nut.Counter != 90 || nut.Height != 0, "Tuni Nut landing did not start the 90-update solve wait.");
        StepRoomEventFrames(89);
        FailIf(nut.Substate != 4 || _saveData.HasGlobalFlag(placedFlag), "Tuni Nut restored Symmetry before the solve wait ended.");
        StepRoomEventFrames(1);
        FailIf(nut.Substate != 5 || _saveData.HasGlobalFlag(placedFlag), "Tuni Nut did not wait for brightening.");
        StepRoomEventFrames(8);
        FailIf(_saveData.HasGlobalFlag(placedFlag), "Tuni Nut completed before the palette thread's terminal update.");
        StepRoomEventFrames(1);
        FailIf(nut.State != 4 || !_saveData.HasGlobalFlag(placedFlag) || quest.BlocksGameplay || _player.CutsceneControlled ||
            _inventory.HasTreasure(TreasureId.TuniNut) || _runtimeState.ReadWramByte(AgesWramAddress.wTmpcfc0) != 1,
            "Tuni Nut completion did not restore input, consume $4c, and signal the sisters.");
        foreach (int room in new[] { 0x02, 0x03, 0x04, 0x12, 0x13, 0x14 })
            FailIf(!_saveData.HasRoomFlag(0, room, 1), $"Tuni Nut omitted present restoration room $0:${room:x2}.");
        FailIf(!nut.BlocksLink(new Vector2(0x78, 0x20)), "Placed Tuni Nut did not block Link.");
        LoadValidationRoom(5, 0xf6);
        nut = _entities.EntityAdapters<TuniNutRoomEntity>().Single();
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(nut.State != 4 || nut.Position != new Vector2(0x78, 0x18) || !nut.Visible,
            "Placed Tuni Nut did not reconstruct from the saved global flag on re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryNutHandoff()
    {
        var quest = _roomEvents.Get<SymmetryEvent>();
        var data = quest.Database;
        foreach (int room in new[] { 0x6f, 0x6e })
        foreach (bool batched in new[] { false, true })
        {
            _inventory.LoseTreasure(TreasureId.TuniNut);
            _saveData.SetGlobalFlag(data.Constant("sister-flag"));
            _saveData.SetGlobalFlag(data.Constant("brother-flag"));
            _saveData.SetGlobalFlag(data.Constant("placed-flag"), false);
            _saveData.SetRoomFlag(3, room, 0x40, false);
            LoadValidationRoom(3, room);
            _player.WarpTo(new Vector2(0x50, 0x68), recordSafe: false);
            var scheduler = new ApplicationFixedUpdateScheduler();
            void Step(int frames)
            {
                // GameRoot updates the room event before the shared reward owner.
                void Tick()
                {
                    StepRoomEventFrames(1);
                    _interactions.Update(1.0 / 60.0, _player);
                }
                if (batched) scheduler.Advance(frames / 60.0, Tick);
                else for (int i = 0; i < frames; i++) scheduler.Advance(1.0 / 60.0, Tick);
            }
            void AwaitText(int text)
            {
                for (int i = 0; i < 150 && !_dialogue.IsOpen; i++) Step(1);
                string expected = DialogueBox.PlainText(data.Commands.OfType<CutsceneShowTextCommand>()
                    .First(c => c.TextId == text).Message);
                FailIf(!_dialogue.IsOpen || _dialogue.CurrentMessage != expected,
                    $"Symmetry $3:${room:x2} expected TX_{text:x4} during nut handoff.");
            }
            Step(8);
            var npc = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0xbf);
            FailIf(!quest.TryInteractNpc(npc), $"Symmetry $3:${room:x2} rejected the nut request.");
            AwaitText(0x2d02);
            _dialogue.Close();
            AwaitText(0x2d04);
            _dialogue.SubmitChoiceForValidation(0);
            AwaitText(0x2d05);
            _dialogue.Close();
            for (int i = 0; i < 150 && !_inventory.HasTreasure(TreasureId.TuniNut); i++) Step(1);
            Step(1); // the grant precedes the held pose by one treasure visit.
            var reward = _interactions.GroundTreasures.Active;
            InitializeGetItemStateForValidation();
            FailIf(!_inventory.HasTreasure(TreasureId.TuniNut) || _inventory.TuniNutState != 0 ||
                !_dialogue.IsOpen || reward is null || !reward.Held || !_player.IsHoldingItemTwoHands,
                $"Symmetry $3:${room:x2} did not present broken Tuni Nut $4c:$00.");
            Step(8);
            FailIf(reward!.Finished || !quest.BlocksGameplay,
                $"Symmetry $3:${room:x2} finished the nut handoff before its textbox closed.");
            _dialogue.Close();
            _player.AdvanceApplicationUpdate();
            Step(3); // allow the giver to consume its remaining $de delay after text release.
            FailIf(_interactions.DialogueOpen || _interactions.GroundTreasures.Active is not null ||
                !reward.Finished || _player.IsHoldingItemTwoHands || _player.CutsceneControlled || quest.BlocksGameplay,
                $"Symmetry $3:${room:x2} retained dialogue/input ownership after closing the Tuni Nut $4c:$00 message.");
            Step(8);
            FailIf(_dialogue.IsOpen || !quest.TryInteractNpc(npc),
                $"Symmetry $3:${room:x2} did not return to waiting for another conversation.");
            AwaitText(0x2d08);
            _dialogue.Close();
            Step(8);
            LoadValidationRoom(0, 0x56);
            LoadValidationRoom(3, room);
            Step(8);
            npc = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0xbf);
            FailIf(!quest.TryInteractNpc(npc), $"Returning to Symmetry $3:${room:x2} retained the reward lock.");
            AwaitText(0x2d08);
            FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0,
                $"Symmetry $3:${room:x2} awarded a duplicate Tuni Nut $4c:$00 on re-entry.");
            _dialogue.Close();
            Step(8);
        }
        GD.Print("Validated both Symmetry brothers' Tuni Nut textbox completion, shared reward ownership, repeat dialogue and re-entry with split/batched updates.");
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryNpcs()
    {
        var quest = _roomEvents.Get<SymmetryEvent>();
        var data = quest.Database;
        foreach (string flag in new[] { "placed-flag", "sister-flag", "brother-flag", "finished-flag" })
            _saveData.SetGlobalFlag(data.Constant(flag), false);
        _saveData.SetRoomFlag(3, 0x6e, 0x40, false);
        _saveData.SetRoomFlag(3, 0x6f, 0x40, false);
        _saveData.SetRoomFlag(5, 0xf6, 0x01, false);
        void Enter(int group, int room)
        {
            LoadValidationRoom(group, room);
            _player.WarpTo(new Vector2(0x50, 0x68), recordSafe: false);
            StepRoomEventFrames(8);
        }
        NpcCharacter Actor(int subid) => _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0xbf && n.Record.SubId == subid);
        void AwaitText(int text)
        {
            for (int i = 0; i < 150 && !_dialogue.IsOpen; i++) StepRoomEventFrames(1);
            string expected = DialogueBox.PlainText(data.Commands.OfType<CutsceneShowTextCommand>().First(c => c.TextId == text).Message);
            FailIf(!_dialogue.IsOpen || _dialogue.CurrentMessage != expected,
                $"Symmetry room ${_rooms.ActiveGroup:x}:${_rooms.CurrentRoom.Id:x2} expected TX_{text:x4}, got '{_dialogue.CurrentMessage}'.");
        }
        void Talk(int subid, int text)
        {
            StepRoomEventFrames(8);
            FailIf(!quest.TryInteractNpc(Actor(subid)), $"Symmetry NPC $bf:${subid:x2} did not accept A.");
            AwaitText(text);
        }
        Enter(3, 0x6e);
        Talk(6, 0x2d0b);
        _dialogue.Close();
        FailIf(_saveData.HasGlobalFlag(data.Constant("brother-flag")), "Symmetry brother claimed a role before speaking to a sister.");
        Enter(5, 0xf6);
        FailIf(!_entities.EntityAdapters<SymmetryRoomEntity>().Select(a => a.Npc.Record.SubId).SequenceEqual(new[] { 8, 9 }),
            "Room $5:$f6 lost the original sister slot order.");
        Talk(9, 0x2d10);
        _dialogue.SubmitChoiceForValidation(1);
        AwaitText(0x2d13);
        _dialogue.Close();
        StepRoomEventFrames(8);
        FailIf(quest.BlocksGameplay || _saveData.HasGlobalFlag(data.Constant("sister-flag")), "Refusing sister $bf:$09 retained input or set the quest flag.");
        Talk(9, 0x2d10);
        _dialogue.SubmitChoiceForValidation(0);
        AwaitText(0x2d11);
        FailIf(!_saveData.HasGlobalFlag(data.Constant("sister-flag")) || !_saveData.HasRoomFlag(5, 0xf6, 1),
            "Sister $bf:$09 did not persist her identity before TX_2d11.");
        _dialogue.SubmitChoiceForValidation(1);
        AwaitText(0x2d14);
        _dialogue.SubmitChoiceForValidation(0);
        AwaitText(0x2d12);
        _dialogue.Close();
        StepRoomEventFrames(8);
        FailIf(!quest.TryInteractNpc(Actor(8)), "Other sister did not accept initial A.");
        StepRoomEventFrames(8);
        Talk(8, 0x2d15);
        _dialogue.Close();
        Enter(5, 0xf6);
        // script selection for returning sisters occurs only after the first A probe.
        FailIf(!quest.TryInteractNpc(Actor(9)), "Returning sister did not accept A.");
        StepRoomEventFrames(8);
        Talk(9, 0x2d12);
        _dialogue.Close();
        Enter(3, 0x6f);
        FailIf(!_saveData.HasRoomFlag(3, 0x6f, 0x40) || !_saveData.HasGlobalFlag(data.Constant("brother-flag")),
            "The first visited brother did not claim the no-nut role on entry.");
        Talk(7, 0x2d00);
        _dialogue.Close();
        Enter(3, 0x6e);
        Talk(6, 0x2d02);
        _dialogue.Close();
        AwaitText(0x2d04);
        _dialogue.SubmitChoiceForValidation(1);
        AwaitText(0x2d07);
        _dialogue.Close();
        Talk(6, 0x2d04);
        _dialogue.SubmitChoiceForValidation(0);
        AwaitText(0x2d05);
        _dialogue.Close();
        for (int i = 0; i < 150 && !_inventory.HasTreasure(TreasureId.TuniNut); i++) StepRoomEventFrames(1);
        FailIf(!_inventory.HasTreasure(TreasureId.TuniNut) || _inventory.TuniNutState != 0,
            "Brother $bf:$06 did not grant broken TREASURE_TUNI_NUT $4c:$00.");
        if (_dialogue.IsOpen) _dialogue.Close();
        StepRoomEventFrames(8);
        Talk(6, 0x2d08);
        _dialogue.Close();
        Enter(3, 0x6f);
        Talk(7, 0x2d01);
        _dialogue.Close();
        _saveData.SetGlobalFlag(data.Constant("placed-flag"));
        foreach (var (group, room, subid, text) in new[] {
            (3,0x6e,6,0x2d0a), (3,0x7e,10,0x2d22), (3,0x7f,11,0x2d22),
            (3,0x8e,4,0x2d23), (3,0xea,0,0x2d0c), (3,0xeb,2,0x2d19),
            (3,0xec,2,0x2d19), (1,0x03,12,0x2d2c), (5,0xf6,8,0x2d18) })
        {
            Enter(group, room);
            Talk(subid, text);
            _dialogue.Close();
        }
        _saveData.SetGlobalFlag(data.Constant("placed-flag"), false);
        Enter(1, 0x03);
        FailIf(_entities.EntityAdapters<SymmetryRoomEntity>().Any(actor => actor.Npc.Record.SubId == 0x0c),
            "Symmetry $bf:$0c must retire its presentation and physical slot before TUNI_NUT_PLACED.");
        Enter(5, 0xf6);
        FailIf(!quest.TryInteractNpc(Actor(8)), "Sister with broken nut did not accept initial A.");
        StepRoomEventFrames(8);
        Talk(8, 0x2d16);
        _dialogue.Close();
        _runtimeState.SetWramByte(AgesWramAddress.wTmpcfc0, 1);
        StepRoomEventFrames(8);
        Talk(8, 0x2d18);
        _dialogue.Close();
        Talk(9, 0x2d18);
        _dialogue.Close();
    }
}
