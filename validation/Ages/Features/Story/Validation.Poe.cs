using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private void LoadPoeValidationRoom(int group, int room)
    {
        LoadValidationRoom(group, room);
        var placed = _entities.EntityAdapters<PoeRoomEntity>().ToArray();
        FailIf(placed.Length != (group == 0 ? 2 : 1) ||
            placed.Any(actor => !actor.NativeInitializationPending || actor.Npc.Visible) ||
            placed.Select(actor => _entities.InteractionSlot(actor.Npc)).Distinct().Count() != placed.Length,
            "Poe placements must retain distinct, invisible state-zero slots until object dispatch.");
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        FailIf(_entities.EntityAdapters<PoeRoomEntity>().Any(actor => actor.NativeInitializationPending),
            "Poe's first interaction pass did not resolve every placed slot.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom07cPoe()
    {
        ValidatePoeScrollPresentation();
        const int group = 0;
        const int room = 0x7c;
        const int tradeItemAddress = 0xc6c0;
        const int tradeObtainedAddress = 0xc69a +
            (TreasureId.TradeItem >> 3);
        const int tradeObtainedMask =
            1 << (TreasureId.TradeItem & 7);

        PoeEvent poeEvent = _roomEvents.Get<PoeEvent>();
        PoeEventDatabase database = poeEvent.Database;
        PoeEventRecord record = database.Record;
        byte originalRoomFlags = _saveData.GetRoomFlags(group, room);
        byte originalTombFlags =
            _saveData.GetRoomFlags(record.TombGroup, record.TombRoom);
        var inventorySnapshot = new byte[0x39];
        _saveData.ReadWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);

        PropertyInfo? frameCounterField = typeof(RoomEntityManager).GetProperty(
            "_enemyFrameCounter",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? frameAccumulatorField = typeof(RoomEntityManager).GetField(
            "_enemyFrameAccumulator",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? rng1Field = typeof(OracleRandom).GetField(
            "_rng1",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? rng2Field = typeof(OracleRandom).GetField(
            "_rng2",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? randomCallsField = typeof(OracleRandom).GetField(
            "<Calls>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? lastRandomField = typeof(OracleRandom).GetField(
            "<LastResult>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FailIf(
            frameCounterField?.GetValue(_entities) is not int originalFrameCounter ||
            frameAccumulatorField?.GetValue(_entities) is not double originalFrameAccumulator ||
            rng1Field?.GetValue(_random) is not byte originalRng1 ||
            rng2Field?.GetValue(_random) is not byte originalRng2 ||
            randomCallsField?.GetValue(_random) is not int originalRandomCalls ||
            lastRandomField?.GetValue(_random) is not OracleRandomResult originalLastRandom,
            "Could not snapshot Poe validation inventory/frame/RNG state.");
        originalFrameCounter = (int)frameCounterField!.GetValue(_entities)!;
        originalFrameAccumulator =
            (double)frameAccumulatorField!.GetValue(_entities)!;
        originalRng1 = (byte)rng1Field!.GetValue(_random)!;
        originalRng2 = (byte)rng2Field!.GetValue(_random)!;
        originalRandomCalls = (int)randomCallsField!.GetValue(_random)!;
        originalLastRandom =
            (OracleRandomResult)lastRandomField!.GetValue(_random)!;

        void SetTradeItemObtained(bool obtained)
        {
            byte flags = _saveData.ReadWramByte(tradeObtainedAddress);
            flags = obtained
                ? (byte)(flags | tradeObtainedMask)
                : (byte)(flags & ~tradeObtainedMask);
            _saveData.WriteWramByte(tradeItemAddress, 0);
            _saveData.WriteWramByte(tradeObtainedAddress, flags);
            _saveData.CommitInventoryChange();

        }

        void SetPoeFlags(bool progress, bool tomb, bool item)
        {
            _saveData.SetRoomFlag(
                group, room, (byte)record.ProgressFlag, progress);
            _saveData.SetRoomFlag(
                group, room, (byte)record.ItemFlag, item);
            _saveData.SetRoomFlag(
                record.TombGroup,
                record.TombRoom,
                (byte)record.ProgressFlag,
                tomb);
        }

        PoeCharacter[] Actors() =>
            _entities.Entities<PoeCharacter>().ToArray();

        PoeCharacter ActiveActor() =>
            Actors().Single(actor => actor.Active);

        CutsceneShowTextCommand Text(int textId) =>
            database.Commands.OfType<CutsceneShowTextCommand>().Single(
                text => text.TextId == textId);

        void ExpectDialogue(int textId, string phase)
        {
            CutsceneShowTextCommand text = Text(textId);
            FailIf(
                !_dialogue.IsOpen ||
                _dialogue.CurrentMessage != DialogueBox.PlainText(text.Message),
                $"Room 0:7c {phase} did not show TX_{textId:x4}.");
            FailIf(_dialogue.Position.Y != 24,
                $"Room 0:7c TX_{textId:x4} must retain its source top position, got Y={_dialogue.Position.Y}.");
        }

        void PositionForTalk()
        {
            _player.WarpTo(new Vector2(0x68, 0x44));
            _player.Face(Vector2I.Up);
        }

        void BeginTalk(int textId, int expectedVariant)
        {
            PositionForTalk();
            PoeCharacter actor = ActiveActor();
            FailIf(
                actor.Record.Var03 != expectedVariant ||
                _entities.FindTalkTarget(_player) != actor ||
                !_interactions.TryInteract(_player),
                $"Room 0:7c Poe variant ${expectedVariant:x2} was not " +
                "reachable through the native A-button path.");
            StepRoomEventFrames(1);
            ExpectDialogue(textId, $"variant ${expectedVariant:x2} dialogue");
            FailIf(
                !poeEvent.BlocksGameplay || !poeEvent.InputDisabled ||
                _player.CutsceneControlled || _runtimeState.ReadField("wDisabledObjects") != 0x81 || _runtimeState.ReadField("wMenuDisabled") != 0x80,
                "poeScript did not disable input before opening dialogue.");
        }

        // pin every combination of the two source $40 predicates and the
        // current room's item bit. State 0 deletes all actors for combinations
        // other than first=(0,0,*) and final=(1,1,0).
        for (int bits = 0; bits < 8; bits++)
        {
            bool progress = (bits & 1) != 0;
            bool tomb = (bits & 2) != 0;
            bool item = (bits & 4) != 0;
            int expectedVariant = !progress && !tomb
                ? record.FirstVariant
                : progress && tomb && !item
                    ? record.FinalVariant
                    : -1;
            SetPoeFlags(progress, tomb, item);
            LoadPoeValidationRoom(group, room);
            PoeCharacter[] actors = Actors();
            PoeCharacter[] active = actors.Where(actor => actor.Active).ToArray();
            FailIf(
                actors.Length != (expectedVariant < 0 ? 0 : 1) ||
                active.Length != actors.Length ||
                (expectedVariant >= 0 &&
                 active[0].Record.Var03 != expectedVariant) ||
                poeEvent.HasState != (expectedVariant >= 0),
                $"Room 0:7c Poe state-0 truth table diverged for " +
                $"progress={progress}, tomb={tomb}, item={item}.");
        }

        SetTradeItemObtained(obtained: false);
        SetPoeFlags(progress: false, tomb: false, item: false);
        var trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        LoadPoeValidationRoom(group, room);

        PoeCharacter first = ActiveActor();
        FailIf(
            first.Record is not
            {
                Id: AgesInteractionId.Poe,
                SubId: 0,
                Var03: 0,
                X: 0x68,
                Y: 0x38,
                SpriteName: "spr_friendlyghost",
                DefaultAnimation: 2,
                CanFace: true
            } ||
            first.Position != new Vector2(0x68, 0x38) ||
            first.Record.UpAnimation != record.Animation0 ||
            first.Record.RightAnimation != record.Animation1 ||
            first.Record.DownAnimation != record.Animation2 ||
            first.Record.LeftAnimation != record.Animation3 ||
            first.CurrentAnimationOpaquePixels == 0 ||
            first.AnimationRate != 0.0f ||
            !poeEvent.HasState || poeEvent.BlocksGameplay ||
            !poeEvent.ButtonSensitive || poeEvent.CurrentCommandIndex != 1,
            "Room 0:7c did not preserve INTERAC_POE's two ordered records, " +
            "placement, directional OAM, or one-update script initialization.");

        // strict script collision is six pixels around Link's ten-pixel probe.
        _player.WarpTo(new Vector2(0x68, 0x48));
        _player.Face(Vector2I.Up);
        FailIf(
            _entities.FindTalkTarget(_player) is not null,
            "Poe talk targeting ignored the strict six-pixel Y boundary.");
        _player.WarpTo(new Vector2(0x68, 0x47));
        FailIf(
            _entities.FindTalkTarget(_player) != first,
            "Poe talk targeting rejected the final Y point inside radius six.");

        BeginTalk(0x0b00, record.FirstVariant);
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            !_saveData.HasRoomFlag(
                group, room, (byte)record.ProgressFlag) ||
            !first.Active || first.Disappearing ||
            Actors().Any(actor =>
                actor.Record.Var03 == record.FinalVariant) ||
            poeEvent.CurrentCommandIndex != 6,
            "First Poe dialogue did not set room bit $40 while retaining " +
            "the already-initialized actor and suppressing a live variant swap.");

        _sound.ClearPlayRequestAudit();
        StepRoomEventFrames(record.DisappearWait);
        FailIf(
            _sound.PlayRequestsFor(record.PoofSound) != 0 ||
            poeEvent.Counter != 1 || first.Disappearing,
            "poeScript's first wait 40 reached SND_POOF one update early.");
        StepRoomEventFrames(1);
        FailIf(
            _sound.PlayRequestsFor(record.PoofSound) != 1 ||
            first.Disappearing || poeEvent.CurrentCommandIndex != 8,
            "poeScript did not play SND_POOF on the wait-40 boundary.");
        StepRoomEventFrames(1);
        FailIf(
            !first.Disappearing || poeEvent.Counter != record.FlickerCount ||
            poeEvent.CurrentCommandIndex != 9 ||
            _entities.FindTalkTarget(_player) is not null,
            "Poe disappearance did not install var3e=30 or retire collision/talk.");
        StepRoomEventFrames(record.FlickerCount - 1);
        FailIf(
            !poeEvent.HasState || !first.Active || poeEvent.Counter != 1 ||
            first.Visible != ((_entities.FrameCounter & record.FlickerMask) != 0),
            "Poe flicker ended before the 30th decrement or ignored wFrameCounter.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.HasState || first.Active || first.Visible ||
            poeEvent.BlocksGameplay || _player.CutsceneControlled,
            "Poe disappearance did not end script/input exactly at var3e=$00.");

        // with only the overworld $40 bit set, neither source state-0 branch
        // survives on re-entry.
        LoadPoeValidationRoom(group, room);
        FailIf(
            Actors().Any(actor => actor.Active) || poeEvent.HasState,
            "Room 0:7c retained a Poe before the tomb $40 prerequisite.");

        SetPoeFlags(progress: true, tomb: true, item: false);
        LoadPoeValidationRoom(group, room);
        PoeCharacter final = ActiveActor();
        FailIf(
            final.Record.Var03 != record.FinalVariant ||
            !poeEvent.ButtonSensitive || poeEvent.CurrentCommandIndex != 1,
            "Both $40 prerequisites did not select final Poe variant $02.");

        BeginTalk(0x0b02, record.FinalVariant);
        _sound.ClearPlayRequestAudit();
        _dialogue.Close();
        StepRoomEventFrames(30);
        FailIf(
            _entities.Entities<GroundTreasurePickup>().Count != 0 ||
            poeEvent.Counter != 1 ||
            _saveData.HasRoomFlag(group, room, (byte)record.ItemFlag),
            "Final Poe's wait 30 granted the Poe Clock one update early.");
        StepRoomEventFrames(1);
        GroundTreasurePickup reward =
            _entities.Entities<GroundTreasurePickup>().Single();
        TreasureObjectRecord rewardObject =
            _treasures.GetObject(record.RewardObject);
        AdvanceRewardToHeldForValidation(reward, _entities);
        InitializeGetItemStateForValidation();
        FailIf(
            reward.Record.TreasureObject != record.RewardObject ||
            reward.Record.SpawnMode != 0 || reward.Record.GrabMode != 2 ||
            !reward.Held || !_player.IsHoldingItemTwoHands ||
            reward.Position != _player.Position + new Vector2(0, -14) ||
            !_inventory.HasTreasure(record.RewardTreasure) ||
            _inventory.TradeItem != record.RewardParameter ||
            !_saveData.HasRoomFlag(group, room, (byte)record.ItemFlag) ||
            !_dialogue.IsOpen ||
            _dialogue.CurrentMessage !=
                DialogueBox.PlainText(rewardObject.Message) ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 2,
            "poeScript giveitem did not grant the Poe Clock through grab " +
            "mode $02 with text, sounds, inventory, and room bit $20.");

        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _player.IsHoldingItemTwoHands ||
            _entities.Entities<GroundTreasurePickup>().Count != 0,
            "Closing Poe Clock text did not release Link and delete the reward.");
        StepRoomEventFrames(3);
        FailIf(
            poeEvent.CurrentCommandIndex != 6 || final.Disappearing,
            "Final Poe did not branch to the shared wait-40 disappearance.");
        StepRoomEventFrames(record.DisappearWait + 2);
        FailIf(
            !final.Disappearing || poeEvent.CurrentCommandIndex != 9,
            "Final Poe did not enter the shared var3e flicker sequence.");
        StepRoomEventFrames(record.FlickerCount);
        FailIf(
            poeEvent.HasState || final.Active ||
            poeEvent.BlocksGameplay || _player.CutsceneControlled,
            "Final Poe did not complete its shared disappearance cleanly.");

        LoadPoeValidationRoom(group, room);
        FailIf(
            Actors().Any(actor => actor.Active) || poeEvent.HasState,
            "Room bit $20 did not suppress final Poe on re-entry.");

        CutsceneCommandTraceEntry[] commandStarts = trace.Entries.Where(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started &&
            entry.Source.Script == "poeScript").ToArray();
        string[] requiredOpcodes =
        [
            "initcollisions", "checkabutton", "jumptablememory",
            "orroomflag", "playsound", "writeobjectbyte", "flicker", "giveitem"
        ];
        FailIf(
            commandStarts.Any(entry => entry.Source.SourceLine <= 0) ||
            requiredOpcodes.Any(opcode =>
                !commandStarts.Any(entry => entry.Source.Opcode == opcode)),
            "Poe typed trace lost source lines or a required script opcode.");

        _saveData.WriteWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);
        _saveData.CommitInventoryChange();

        foreach (byte flag in new byte[] { 1, 2, 4, 8, 0x10, 0x20, 0x40, 0x80 })
        {
            _saveData.SetRoomFlag(
                group, room, flag, (originalRoomFlags & flag) != 0);
            _saveData.SetRoomFlag(
                record.TombGroup,
                record.TombRoom,
                flag,
                (originalTombFlags & flag) != 0);
        }
        _roomEvents.CommandTraceSink = null;
        // this scenario intentionally advances wFrameCounter to validate the
        // source flicker mask and reloads the room for every state-0 predicate,
        // regenerating the shared placement buffer each time. Restore the
        // harness phase and RNG so later independent enemy trajectories do not
        // inherit this test's duration or room-parse calls.
        frameCounterField.SetValue(_entities, originalFrameCounter);
        frameAccumulatorField.SetValue(_entities, originalFrameAccumulator);
        rng1Field.SetValue(_random, originalRng1);
        rng2Field.SetValue(_random, originalRng2);
        randomCallsField.SetValue(_random, originalRandomCalls);
        lastRandomField.SetValue(_random, originalLastRandom);

        GD.Print("Validated room 0:7c Poe $59:$00 variants: source state-0 " +
            "truth table, one-update typed script initialization, strict " +
            "$06 talk geometry, exact TX_0b00/TX_0b02 and 40/30-update waits, " +
            "fixed selected-actor lifetime, 30-update frame-mask flicker, " +
            "two-hand Poe Clock reward, and room-bit persistence.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom22ePoe()
    {
        PoeEvent poeEvent = _roomEvents.Get<PoeEvent>();
        PoeEventDatabase database = poeEvent.Database;
        PoeEventRecord record = database.Record;
        int group = record.TombGroup;
        int room = record.TombRoom;
        byte originalRoomFlags =
            _saveData.GetRoomFlags(record.Group, record.Room);
        byte originalTombFlags = _saveData.GetRoomFlags(group, room);
        PropertyInfo? frameCounterField = typeof(RoomEntityManager).GetProperty(
            "_enemyFrameCounter",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? frameAccumulatorField = typeof(RoomEntityManager).GetField(
            "_enemyFrameAccumulator",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? rng1Field = typeof(OracleRandom).GetField(
            "_rng1",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? rng2Field = typeof(OracleRandom).GetField(
            "_rng2",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? randomCallsField = typeof(OracleRandom).GetField(
            "<Calls>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo? lastRandomField = typeof(OracleRandom).GetField(
            "<LastResult>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        FailIf(
            frameCounterField?.GetValue(_entities) is not int originalFrameCounter ||
            frameAccumulatorField?.GetValue(_entities) is not double originalFrameAccumulator ||
            rng1Field?.GetValue(_random) is not byte originalRng1 ||
            rng2Field?.GetValue(_random) is not byte originalRng2 ||
            randomCallsField?.GetValue(_random) is not int originalRandomCalls ||
            lastRandomField?.GetValue(_random) is not OracleRandomResult originalLastRandom,
            "Could not snapshot room 2:2e Poe validation frame/RNG state.");
        originalFrameCounter = (int)frameCounterField!.GetValue(_entities)!;
        originalFrameAccumulator =
            (double)frameAccumulatorField!.GetValue(_entities)!;
        originalRng1 = (byte)rng1Field!.GetValue(_random)!;
        originalRng2 = (byte)rng2Field!.GetValue(_random)!;
        originalRandomCalls = (int)randomCallsField!.GetValue(_random)!;
        originalLastRandom =
            (OracleRandomResult)lastRandomField!.GetValue(_random)!;

        void SetPoeFlags(bool progress, bool tomb, bool item)
        {
            _saveData.SetRoomFlag(
                record.Group,
                record.Room,
                (byte)record.ProgressFlag,
                progress);
            _saveData.SetRoomFlag(
                record.Group,
                record.Room,
                (byte)record.ItemFlag,
                item);
            _saveData.SetRoomFlag(
                group,
                room,
                (byte)record.ProgressFlag,
                tomb);
        }

        PoeCharacter[] Actors() =>
            _entities.Entities<PoeCharacter>().ToArray();

        // the tomb predicate ignores room 0:7c's item bit: var03 $01 survives
        // exactly when the first encounter has set $40 and this room has not.
        for (int bits = 0; bits < 8; bits++)
        {
            bool progress = (bits & 1) != 0;
            bool tomb = (bits & 2) != 0;
            bool item = (bits & 4) != 0;
            bool expectedActive = progress && !tomb;
            SetPoeFlags(progress, tomb, item);
            LoadPoeValidationRoom(group, room);
            PoeCharacter[] actors = Actors();
            FailIf(
                actors.Length != (expectedActive ? 1 : 0) ||
                actors.Any(actor => actor.Record.Var03 != record.TombVariant || !actor.Active) ||
                poeEvent.HasState != expectedActive,
                $"Room 2:2e Poe state-0 predicate diverged for " +
                $"progress={progress}, tomb={tomb}, item={item}.");
        }

        SetPoeFlags(progress: true, tomb: false, item: false);
        var trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        LoadPoeValidationRoom(group, room);

        PoeCharacter tombPoe = Actors().Single();
        Vector2 start = new(0x50, 0x20);
        FailIf(
            tombPoe.Record is not
            {
                Group: 2,
                Room: 0x2e,
                Id: AgesInteractionId.Poe,
                SubId: 0,
                Var03: 1,
                X: 0x50,
                Y: 0x20,
                SpriteName: "spr_friendlyghost",
                DefaultAnimation: 2,
                CanFace: true
            } ||
            !tombPoe.Active || tombPoe.Position != start ||
            tombPoe.Record.UpAnimation != record.Animation0 ||
            tombPoe.Record.RightAnimation != record.Animation1 ||
            tombPoe.Record.DownAnimation != record.Animation2 ||
            tombPoe.Record.LeftAnimation != record.Animation3 ||
            tombPoe.CurrentAnimationOpaquePixels == 0 ||
            tombPoe.AnimationRate != 0.0f ||
            !poeEvent.HasState || poeEvent.BlocksGameplay ||
            !poeEvent.ButtonSensitive || poeEvent.CurrentCommandIndex != 1 ||
            !_entities.BlocksLink(tombPoe.Position),
            "Room 2:2e did not instantiate its sole INTERAC_POE at " +
            "$20/$50 with native graphics, initialization, and collision.");

        // strict script collision is six pixels around Link's ten-pixel probe.
        _player.WarpTo(new Vector2(0x50, 0x30));
        _player.Face(Vector2I.Up);
        FailIf(
            _entities.FindTalkTarget(_player) is not null,
            "Room 2:2e Poe talk targeting ignored the strict $06 Y boundary.");
        _player.WarpTo(new Vector2(0x50, 0x2f));
        FailIf(
            _entities.FindTalkTarget(_player) != tombPoe ||
            !_interactions.TryInteract(_player),
            "Room 2:2e Poe rejected the final Y point inside radius $06.");
        StepRoomEventFrames(1);
        CutsceneShowTextCommand tombText =
            database.Commands.OfType<CutsceneShowTextCommand>().Single(
                text => text.TextId == 0x0b01);
        FailIf(
            !_dialogue.IsOpen ||
            _dialogue.CurrentMessage != DialogueBox.PlainText(tombText.Message) ||
            !poeEvent.BlocksGameplay || !poeEvent.InputDisabled ||
            _player.CutsceneControlled || _runtimeState.ReadField("wDisabledObjects") != 0x81 || _runtimeState.ReadField("wMenuDisabled") != 0x80,
            "Room 2:2e Poe did not show TX_0b01 with input disabled.");

        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            !_saveData.HasRoomFlag(
                group, room, (byte)record.ProgressFlag) ||
            !_saveData.HasRoomFlag(
                record.Group, record.Room, (byte)record.ProgressFlag) ||
            !tombPoe.Active || poeEvent.CurrentCommandIndex != 14,
            "The tomb branch did not set room 2:2e bit $40 while retaining " +
            "the initialized actor and room 0:7c progress.");

        StepRoomEventFrames(30);
        FailIf(
            poeEvent.Counter != 1 || tombPoe.NoFace ||
            tombPoe.Position != start,
            "The tomb branch's wait 30 reached var3f=$01 one update early.");
        StepRoomEventFrames(1);
        FailIf(
            !tombPoe.NoFace || tombPoe.Disappearing ||
            tombPoe.Position != start || poeEvent.CurrentCommandIndex != 16 ||
            poeEvent.Counter != 1,
            "The wait-30 boundary did not install Poe var3f=$01 exactly.");

        // var3f selects interactionAnimate plus priority/terrain only. It must
        // retire normal pass prevention before scripted movement begins.
        _player.WarpTo(start);
        Vector2 playerStart = _player.Position;
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 17 ||
            tombPoe.Position != start || _player.Position != playerStart ||
            _entities.BlocksLink(tombPoe.Position) ||
            _entities.FindTalkTarget(_player) is not null,
            "Poe var3f=$01 retained NPC blocking, pushing, or talk behavior.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 18 ||
            tombPoe.CurrentScriptAnimationSource != record.Animation2,
            "The tomb path did not select animation $02 before moving down.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 19 || tombPoe.Position != start,
            "The tomb path's angle $10 command moved the Poe early.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.Counter != 0x49 || tombPoe.Position != start,
            "applyspeed $49 moved on its counter-install update.");
        StepRoomEventFrames(0x49 - 1);
        Vector2 firstTurn = new(0x50, 0x68);
        FailIf(
            poeEvent.Counter != 1 || tombPoe.Position != firstTurn ||
            _player.Position != playerStart,
            "The tomb Poe did not move exactly 72 pixels down at SPEED_100.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 20 ||
            tombPoe.Position != firstTurn,
            "applyspeed $49 moved on its terminal-zero update.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 21 ||
            tombPoe.CurrentScriptAnimationSource != record.Animation1,
            "The tomb path did not select animation $01 before moving right.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 22 ||
            tombPoe.Position != firstTurn,
            "The tomb path's angle $08 command moved the Poe early.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.Counter != 0x39 || tombPoe.Position != firstTurn,
            "applyspeed $39 moved on its counter-install update.");
        StepRoomEventFrames(0x39 - 1);
        Vector2 destination = new(0x88, 0x68);
        FailIf(
            poeEvent.Counter != 1 || tombPoe.Position != destination ||
            _player.Position != playerStart,
            "The tomb Poe did not move exactly 56 pixels right at SPEED_100.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 23 ||
            tombPoe.Position != destination,
            "applyspeed $39 moved on its terminal-zero update.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.CurrentCommandIndex != 6 ||
            poeEvent.Counter != record.DisappearWait ||
            tombPoe.Position != destination,
            "The tomb movement did not branch to and install the shared wait.");

        _sound.ClearPlayRequestAudit();
        StepRoomEventFrames(record.DisappearWait - 1);
        FailIf(
            _sound.PlayRequestsFor(record.PoofSound) != 0 ||
            poeEvent.Counter != 1 || tombPoe.Disappearing,
            "The tomb Poe's shared wait 40 reached SND_POOF early.");
        StepRoomEventFrames(1);
        FailIf(
            _sound.PlayRequestsFor(record.PoofSound) != 1 ||
            tombPoe.Disappearing || poeEvent.CurrentCommandIndex != 8,
            "The tomb Poe did not play SND_POOF on the wait-40 boundary.");
        StepRoomEventFrames(1);
        FailIf(
            !tombPoe.Disappearing ||
            poeEvent.Counter != record.FlickerCount ||
            poeEvent.CurrentCommandIndex != 9,
            "The tomb Poe did not install the shared var3e=30 flicker.");
        StepRoomEventFrames(record.FlickerCount - 1);
        FailIf(
            !poeEvent.HasState || !tombPoe.Active ||
            poeEvent.Counter != 1 ||
            tombPoe.Visible !=
                ((_entities.FrameCounter & record.FlickerMask) != 0),
            "The tomb Poe's frame-mask flicker ended before decrement 30.");
        StepRoomEventFrames(1);
        FailIf(
            poeEvent.HasState || tombPoe.Active || tombPoe.Visible ||
            poeEvent.BlocksGameplay || _player.CutsceneControlled,
            "The tomb Poe did not restore input and delete at var3e=$00.");

        LoadPoeValidationRoom(group, room);
        FailIf(
            Actors().Length != 0 || poeEvent.HasState,
            "Room 2:2e bit $40 did not suppress the Poe on re-entry.");

        CutsceneCommandTraceEntry[] commandStarts = trace.Entries.Where(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started &&
            entry.Source.Script == "poeScript").ToArray();
        string[] requiredOpcodes =
        [
            "showtext", "orroomflag", "writeobjectbyte", "setspeed",
            "setanimation", "setangle", "applyspeed", "scriptjump",
            "playsound", "flicker"
        ];
        FailIf(
            commandStarts.Any(entry => entry.Source.SourceLine <= 0) ||
            requiredOpcodes.Any(opcode =>
                !commandStarts.Any(entry => entry.Source.Opcode == opcode)),
            "Room 2:2e Poe trace lost source lines or a tomb-path opcode.");

        foreach (byte flag in new byte[] { 1, 2, 4, 8, 0x10, 0x20, 0x40, 0x80 })
        {
            _saveData.SetRoomFlag(
                record.Group,
                record.Room,
                flag,
                (originalRoomFlags & flag) != 0);
            _saveData.SetRoomFlag(
                group,
                room,
                flag,
                (originalTombFlags & flag) != 0);
        }
        _roomEvents.CommandTraceSink = null;
        frameCounterField.SetValue(_entities, originalFrameCounter);
        frameAccumulatorField.SetValue(_entities, originalFrameAccumulator);
        rng1Field.SetValue(_random, originalRng1);
        rng2Field.SetValue(_random, originalRng2);
        randomCallsField.SetValue(_random, originalRandomCalls);
        lastRandomField.SetValue(_random, originalLastRandom);

        GD.Print("Validated room 2:2e Poe $59:$00 var03 $01: source state-0 " +
            "predicate, sole placement, strict $06 talk geometry, TX_0b01, " +
            "room bit $40, exact wait 30, nonblocking var3f movement from " +
            "$20/$50 through $68/$50 to $68/$88, and shared poof/flicker.");
    }
}
