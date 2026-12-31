using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateInitialNayruPossessionCounters()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        foreach (bool batched in new[] { false, true })
        {
            _saveData.SetRoomFlag(0, 0x39, OracleSaveData.RoomFlag40, false);
            LoadNayruIntroValidationRoom();
            NayruIntroEvent intro = _roomEvents.Get<NayruIntroEvent>();
            ICutsceneCommandHost host = intro;
            host.RunNativeHandler("SetupNayruPossessionScene");
            host.RunNativeHandler("SpawnGhostVeran");
            NpcCharacter nayru = intro.ActorRegistry["Nayru"];
            NpcCharacter ralph = intro.ActorRegistry["Ralph"];
            nayru.Position = new Vector2(120, 24);
            ralph.Position = new Vector2(136, 80);
            var hold = new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeBlockingCommand>()
                .Single(command=>command.Handler=="PossessionWhiteHold");
            FailIf(!host.UpdateNativeHandler(hold.Handler,null,hold.Frames-1,hold.Frames,hold.Payload),
                "Native cutscene hold must publish the possession signal on its last visit.");
            FieldInfo stage = typeof(NayruIntroEvent).GetField("_nayruStage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            stage.SetValue(intro, Enum.ToObject(stage.FieldType, 12));
            intro.CommandRunner.Start([new CutsceneWaitFramesCommand(new NayruIntroEventDatabase().Commands[0].Source, 1000)]);
            SomariaPrivate<HashSet<string>>(intro, "_ghostReactionActors").Clear();
            // Source phase acceptance is a real visit before the 1-based
            // movement interval measured by this isolated counter fixture.
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            int previous = 0;
            foreach (int frame in new[] { 154, 155, 224, 225, 282, 283, 284, 352, 353, 558, 559 })
            {
                StepGameplayUpdates(frame - previous, Vector2.Zero, batched: batched);
                previous = frame;
                float expectedNayruY = 24 + Math.Clamp(frame - 153, 0, 128) / 8.0f;
                float expectedRalphY = 80 + Math.Clamp(frame - 223, 0, 128) / 8.0f;
                FailIf(nayru.Position.Y != expectedNayruY || ralph.Position.Y != expectedRalphY ||
                    _saveData.HasRoomFlag(0, 0x39, OracleSaveData.RoomFlag40) != (frame >= 558),
                    $"Possession source update {frame}, batch={batched}: Nayru Y={nayru.Position.Y}/{expectedNayruY}, Ralph Y={ralph.Position.Y}/{expectedRalphY}, room40={_saveData.HasRoomFlag(0, 0x39, OracleSaveData.RoomFlag40)}.");
            }
            intro.Cancel();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateInitialNayruSingingBoundary()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        foreach (bool batched in new[] { false, true })
        {
            LoadNayruIntroValidationRoom();
            NayruIntroEvent intro = _roomEvents.Get<NayruIntroEvent>();
            _player.WarpTo(new Vector2(0x38, 0x68), recordSafe: false);
            StepGameplayUpdates(batched ? 5 : 2, Vector2.Zero);
            // Isolate the screen while retaining the actual prelude's Link owner.
            _player.BeginCutsceneControl(owner: intro);
            _player.InitializeNativeCutsceneAppearance();
            _player.SetNativeCutsceneAnimation(1);
            typeof(NayruIntroEvent).GetMethod("BeginNayruSingingScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(intro, null);
            var frozen = _entities.Entities<NpcCharacter>().Where(actor => actor.Active)
                .Select(actor => (Actor: actor, actor.Position, Frame: actor.CurrentAnimationFrame)).ToArray();
            StepGameplayUpdates(11, Vector2.Zero, batched: batched);
            int randomCalls = _entities.RandomCalls;
            FailIf(intro.CurrentStage != 10, "Nayru singing did not begin after its 11-update fade.");
            FailIf(_runtimeState.ReadWramByte(0xd01a) != 0x41 || _player.Visible,
                "Singing state1 must clear only native Link visibility bit7.");
            // the first replay's screen is queued for deletion until this
            // host frame ends; inspect the current event-owned screen.
            NayruSingingScreen singing = (NayruSingingScreen)typeof(NayruIntroEvent)
                .GetField("_nayruSingingScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(intro)!;
            int scroll = 0;
            for (int update = 0; update < 8; update++)
            {
                StepGameplayUpdates(1, Vector2.Zero);
                if ((_entities.FrameCounter & 7) == 0) scroll++;
                FailIf(singing.ScrollX != scroll,
                    $"Nayru singing SCX at frame ${_entities.FrameCounter:x2}, update {update}, batch={batched}: expected {scroll}, got {singing.ScrollX}.");
            }
            StepGameplayUpdates(351, Vector2.Zero, batched: batched);
            StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
            FailIf(intro.CurrentStage != 10,
                "Nayru singing accepted A with exactly $00f0 updates remaining; the source requires less.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(frozen.Any(entry => entry.Actor.Position != entry.Position || entry.Actor.CurrentAnimationFrame != entry.Frame) ||
                _entities.RandomCalls != randomCalls,
                "Nayru singing updated room actors/effects or consumed world RNG while updateAllObjects was skipped.");
            FailIf(_runtimeState.ReadWramByte(0xd01a) != 0x41,
                "Singing state2 must retain the hidden native Link register.");
            StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
            FailIf(intro.CurrentStage != 11, "Nayru singing rejected a new A press below $00f0 remaining.");
            StepGameplayUpdates(10, Vector2.Zero, batched: batched);
            FailIf(intro.CurrentStage != (int)NayruStage.SingingRestoreRoom || _hud.Visible,
                "The outgoing palette thread must finish before the next room restore update.");
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(intro.CurrentStage != (int)NayruStage.Script || !_hud.Visible,
                "Skipping Nayru's song failed to restore the scene after its outgoing fade.");
            FailIf(_runtimeState.ReadWramByte(0xd01a) != 0xc1 || !_player.Visible,
                "Singing state3 must restore native Link visibility without changing lower flags.");
            // the ROM restores on update 4442 and opens Ralph's first text on 4527.
            StepGameplayUpdates(84, Vector2.Zero, batched: batched);
            FailIf(_dialogue.IsOpen, "Ralph's first post-song textbox opened early.");
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(!_dialogue.IsOpen, "Ralph's script waited for presentation before opening its textbox.");
            _dialogue.Close();
            intro.Cancel();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateInitialNayruRecovery()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        foreach (bool batched in new[] { false, true })
        {
            LoadNayruIntroValidationRoom();
            NayruIntroEvent intro = _roomEvents.Get<NayruIntroEvent>();
            ICutsceneCommandHost host = intro;
            _player.BeginCutsceneControl(owner: intro);
            intro.BeginNayruAftermath();
            var aftermathPortal = _entities.Entities<TimePortal>().Single();
            var source = NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot);
            int address = source.Entry("objectData7725");
            var ralphPlacement = source.At(address, "objectData7725");
            var impaPlacement = source.At(ralphPlacement.Next, "objectData7725");
            var portalPlacement = source.At(impaPlacement.Next, "objectData7725");
            FailIf(portalPlacement.Id != 0xe1 || aftermathPortal.NativeSubId != portalPlacement.SubId ||
                aftermathPortal.Position != new Vector2(portalPlacement.X, portalPlacement.Y) ||
                aftermathPortal.NativeSubId != 0x40,
                "Nayru aftermath must allocate the original objectData7725 portal variant before state zero.");
            var database = new NayruIntroEventDatabase();
            FieldInfo stage = typeof(NayruIntroEvent).GetField("_nayruStage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            stage.SetValue(intro, Enum.ToObject(stage.FieldType, 12));
            intro.CommandRunner.Start([new CutsceneWaitFramesCommand(database.Commands[0].Source, 1000)]);
            FailIf(_currentRoom.TemporaryBackgroundPaletteBlend != 1,
                "Nayru aftermath did not reinstall PALH_99 on returning to room 0:39.");
            intro.BeginAftermathPaletteTransition();
            StepGameplayUpdates(31, Vector2.Zero, batched: batched);
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_currentRoom.TemporaryBackgroundPaletteBlend != 0,
                "Signal $1e did not finish restoring the normal background palette in 32 updates.");
            // Clean US cold-boot visits 12768–12769: palette idle is visible
            // while state11 still owns the main handler. Its final visit
            // publishes $1f without advancing the cutscene01 pirate course.
            FailIf(!intro.OwnsGameLogic,
                "Nayru state11 must retain its main handler until the next idle-palette poll.");
            _saveData.SetGlobalFlag(AgesGlobalFlag.PiratesGone, false);
            _saveData.WriteWramByte(AgesWramAddress.wPirateShipRoom, 0xb6);
            _saveData.WriteWramByte(AgesWramAddress.wPirateShipY, 0x48);
            _saveData.WriteWramByte(AgesWramAddress.wPirateShipX, 0x48);
            _saveData.WriteWramByte(AgesWramAddress.wPirateShipAngle, 2);
            _saveData.WriteWramByte(AgesWramAddress.wPlaytimeCounter, 1);
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(intro.OwnsGameLogic || _runtimeState.ReadWramByte(0xcfd0) != 0x1f ||
                _saveData.ReadWramByte(AgesWramAddress.wPirateShipY) != 0x48,
                "State11 must select ordinary gameplay on its terminal visit without moving the offscreen ship.");
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(_saveData.ReadWramByte(AgesWramAddress.wPirateShipY) != 0x49,
                "The next even ordinary cutscene01 visit must advance the offscreen ship during aftermath dialogue scripting.");
            _entities.RuntimeState.SetWramByte(0xcfd0, 0x20);
            intro.FinishAftermathRalphDeparture();
            int randomCalls = _entities.RandomCalls;
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_entities.RandomCalls != randomCalls,
                "Impa shook on the signal-$20 observation update before installing counter $3c.");
            StepGameplayUpdates(59, Vector2.Zero, batched: batched);
            NpcCharacter impa = intro.ActorRegistry["AftermathImpaCollapsed"];
            FailIf(_entities.RandomCalls != randomCalls + 59 || impa.Position.Y != 0x68 ||
                impa.Position.X is not (0x37 or 0x38),
                "Impa recovery did not consume exactly 59 shared RNG values with the source one-pixel X shake.");
            var body = _entities.EntityAdapters<ImpaAftermathRoomEntity>().Single();
            int originalSlot = _entities.InteractionSlots.RequireIndex(body);
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(body.ReadByte(0x45)!=2 || body.ReadByte(0x46)!=0,
                "Impa's source zero-counter visit must enter substate 2.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(body.ReadByte(0x46)!=120, "ImpaScript1 must install its native 120-update wait.");
            StepGameplayUpdates(119, Vector2.Zero, batched: batched);
            FailIf(body.ReadByte(0x46)!=1 || _entities.RandomCalls != randomCalls + 59,
                "Impa recovery completed early or consumed RNG during the script wait.");
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(body.ReadByte(0x46)!=0 || !intro.ActorRegistry.ContainsKey("AftermathImpaCollapsed"),
                "Impa must select her waking animation before restoring the normal graphics.");
            Vector2 shakenPosition = impa.Position;
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(!ReferenceEquals(intro.ActorRegistry["AftermathImpa"], impa) ||
                _entities.InteractionSlots.RequireIndex(body)!=originalSlot || impa.Position != shakenPosition ||
                body.ReadByte(0x46)!=60,
                "Impa recovery must restore the normal sheet in her original slot and preserve the final shake position.");
            intro.Cancel();
            StepGameplayUpdates(2, Vector2.Zero);
            FailIf(_player.CutsceneControlled || _saveData.HasGlobalFlag(GlobalFlag.IntroDone),
                "Cancelling aftermath recovery retained control or set completion.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateInitialNayruStoneChild()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        foreach (bool batched in new[] { false, true })
        {
            LoadNayruIntroValidationRoom();
            NayruIntroEvent intro = _roomEvents.Get<NayruIntroEvent>();
            intro.BeginNayruVignette(2);
            using (var pass = _entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player))
                while (pass.MoveNext()) { }
            FieldInfo stage = typeof(NayruIntroEvent).GetField("_nayruStage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            stage.SetValue(intro, Enum.ToObject(stage.FieldType, 12));
            intro.CommandRunner.Start([new CutsceneWaitFramesCommand(
                new NayruIntroEventDatabase().Commands[0].Source, 1000)]);
            var vignette = (NayruStoneChildVignette)typeof(NayruIntroEvent)
                .GetField("_stoneChildVignette", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(intro)!;
            NpcCharacter boy = intro.ActorRegistry["VignetteBoy"];
            NpcCharacter lady = intro.ActorRegistry["VignetteLady"];
            int previous = 0;
            // independently counted from scripts.s: SPEED_100 moves $50/$50/$30,
            // SPEED_040 applyspeed $40, then lady SPEED_280 moves $0e/$0d.
            // Movement initialization and its zero update do not translate.
            foreach ((int frame, float x, int signal) in new[]
            {
                (2, 120f, 0), (81, 41f, 0), (82, 41f, 0),
                (91, 41f, 0), (170, 120f, 0), (180, 120f, 0),
                (227, 73f, 0), (278, 73f, 0), (279, 73f, 1),
                (368, 73f, 1), (369, 73f, 2), (370, 73f, 2),
                (433, 57.25f, 2), (434, 57.25f, 2), (464, 57.25f, 2),
                (465, 57.25f, 3), (480, 57.25f, 3), (498, 57.25f, 3),
                (516, 57.25f, 3), (576, 57.25f, 3), (596, 57.25f, 3),
                (655, 57.25f, 3), (656, 57.25f, 3)
            })
            {
                StepGameplayUpdates(frame - previous, Vector2.Zero, batched: batched);
                previous = frame;
                FailIf(boy.Position != new Vector2(x, 72) ||
                    _entities.RuntimeState.ReadWramByte(0xcfd1) != signal || vignette.Complete != (frame == 656),
                    $"Stone-child source boundary {frame}, batch={batched}: boy={boy.Position}, signal=${_entities.RuntimeState.ReadWramByte(0xcfd1):x2}, complete={vignette.Complete}.");
                // checkmemoryeq yields on its successful update before setspeed.
                Vector2 expectedLady = frame < 480 ? new(104, 40) : frame < 498 ? new(104, 72.5f) : new(74, 72.5f);
                FailIf(lady.Position != expectedLady,
                    $"Old lady $3d:$01 boundary {frame}: expected {expectedLady}, got {lady.Position}.");
                if (frame >= 369)
                {
                    Color[] palette = (Color[])typeof(NpcCharacter).GetField("_paletteOverride", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(boy)!;
                    FailIf(!palette.SequenceEqual(new NayruIntroEventDatabase().StoneSpritePalette),
                        "The boy did not retain stone palette $06 through script fallthrough and lady recovery.");
                }
            }
            intro.Cancel();
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_player.CutsceneControlled || intro.ActorRegistry.Count != 0 || _saveData.HasGlobalFlag(GlobalFlag.IntroDone),
                "Cancelling the stone-child vignette retained actors/control or marked the intro complete.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateInitialNayruBearReplay()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        _saveData.SetRoomFlag(0, 0x39, OracleSaveData.RoomFlag80);
        foreach (bool batched in new[] { false, true })
        {
            LoadNayruIntroValidationRoom();
            NayruIntroEvent intro = _roomEvents.Get<NayruIntroEvent>();
            NpcCharacter bear = intro.ActorRegistry["Bear"];
            _player.WarpTo(new Vector2(0x58, 0x48), recordSafe: false);
            StepGameplayUpdates(24, Vector2.Up, ["move_up"], batched: batched);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                StepGameplayUpdates(1, Vector2.Zero);
                StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                FailIf(!_dialogue.IsOpen || _dialogue.CurrentMessage != "Sit here and\nlisten. How\ncharming..." ||
                    bear.Position != new Vector2(0x58, 0x28) || intro.BlocksGameplay,
                    $"Room 0:39 bear $5d:$00 did not retain @alreadyMovedDown/TX_5703 on repeat {repeat}, batch={batched}.");
                _dialogue.Close();
                StepGameplayUpdates(110, Vector2.Zero, batched: batched);
                FailIf(bear.Position != new Vector2(0x58, 0x28) || _player.CutsceneControlled,
                    "Replaying the bear conversation moved him again or retained cutscene control.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateInitialNayruObjectArithmetic()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        LoadNayruIntroValidationRoom();
        NayruIntroEvent intro = _roomEvents.Get<NayruIntroEvent>();
        ICutsceneCommandHost host = intro;
        host.RunNativeHandler("SetupNayruPossessionScene");
        host.RunNativeHandler("SpawnGhostVeran");
        NpcCharacter ghost = intro.ActorRegistry["GhostVeran"];
        ghost.Position = new Vector2(100, 100);
        // speedTable SPEED_200/$1c = -$016a on both axes. The helper
        // decrements var38=$11 first, then applies that vector twice.
        for (int update = 0; update < 17; update++)
        {
            bool done = host.UpdateNativeHandler("ObjectMovement", new CutsceneActorId("GhostVeran"),
                update, 17, "80,28,-1,2,1,0");
            int moves = Math.Min(update + 1, 16);
            Vector2 expected = new(100 - moves * 0x16a * 2 / 256.0f, 100 - moves * 0x16a * 2 / 256.0f);
            FailIf(ghost.Position != expected || done != (update == 16),
                $"Ghost Veran $3e:$00 helper update {update}: {ghost.Position}, expected {expected}; zero must not move.");
        }
        ghost.Position = new Vector2(100, 100);
        for (int update = 0; update < 35; update++)
        {
            bool done = host.UpdateNativeHandler("GhostFlight", new CutsceneActorId("GhostVeran"),
                update, 35, "80,28,-1,2,1,0");
            int moves = Math.Min((update + 1) / 2, 16);
            Vector2 expected = new(100 - moves * 0x16a * 2 / 256.0f, 100 - moves * 0x16a * 2 / 256.0f);
            FailIf(ghost.Position != expected || done != (update == 34),
                $"Copied ghost script lost wait 1 / in-buffer jump cadence at update {update}.");
        }
        // The native charge changes xh only, not the retained $f4
        // fractional byte, and applyspeed installs counter2 before moving.
        ghost.Position = new Vector2(121 + 0xf4 / 256f, 120 + 0x9b / 256f);
        var charge = new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeYieldCommand>()
            .Single(command=>command.Handler.StartsWith("BeginGhostCharge:",StringComparison.Ordinal));
        var parallel = new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeBlockingCommand>()
            .Single(command=>command.Handler=="ParallelObjectMovement");
        host.RunNativeHandler(charge.Handler);
        Vector2 chargeStart = new(0x78 + 0xf4 / 256f, 120 + 0x9b / 256f);
        FailIf(ghost.Position!=chargeStart,"Native xh write must preserve the ghost's low coordinate byte.");
        host.UpdateNativeHandler(parallel.Handler,null,0,parallel.Frames,parallel.Payload);
        FailIf(ghost.Position!=chargeStart,"Native applyspeed setup visit must not move the ghost.");
        host.UpdateNativeHandler(parallel.Handler,null,1,parallel.Frames,parallel.Payload);
        FailIf(ghost.Position!=chargeStart + Vector2.Up*3,"Native charge must apply SPEED_300 on the first counter-decrement visit.");
        intro.BeginNayruAftermath();
        NpcCharacter ralph = intro.ActorRegistry["AftermathRalph"];
        ralph.Position = new Vector2(100, 100);
        foreach ((int speed, int counter, int expectedFixed) in new[] { (5, 0x41, 92 * 256), (10, 0x25, 83 * 256) })
        {
            for (int update = 0; update <= counter; update++)
                host.UpdateNativeHandler("ObjectMovement", new CutsceneActorId("AftermathRalph"),
                    update, counter + 1, $"{speed},24,-1,1,1,1");
            FailIf(ralph.Position.X * 256 != expectedFixed,
                $"Ralph $37:$02 lost SPEED_020/$41 then SPEED_040/$25: X={ralph.Position.X}.");
        }
        OracleRandom replay = new();
        replay.RestoreState(_random.CaptureState());
        int randomCalls = _entities.RandomCalls;
        intro.BeginNayruVignette(1);
        using (var pass = _entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player))
            while (pass.MoveNext()) { }
        var monkeys = _entities.EntityAdapters<MonkeyDisappearanceRoomEntity>()
            .OrderBy(actor => _entities.InteractionSlots.RequireIndex(actor)).ToArray();
        FailIf(_entities.RandomCalls != randomCalls + 20 ||
            !monkeys.Select(monkey => monkey.Placement.Index).SequenceEqual(new[] { 0, 9, 8, 7, 6, 5, 4, 3, 2, 1 }),
            "Monkey cutscene lost parent/descending-child object order or two RNG calls per initializer.");
        foreach (MonkeyDisappearanceRoomEntity monkey in monkeys)
        {
            int delay = replay.Next().Value & 0x0f;
            int[] speeds = [-0x80, -0xa0, -0x70, -0x90];
            int speed = speeds[replay.Next().Value & 3];
            FailIf(monkey.StartupDelay != delay || monkey.JumpSpeedZ != speed,
                $"Monkey var03=${monkey.Placement.Index:x2} did not receive its ordered source RNG bytes.");
        }
        intro.Cancel();
    }

    [Godot.IgnoreMember]
    private void ValidateInitialNayruLinkedGift()
    {
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetLinkedGame(true);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
        LoadNayruIntroValidationRoom();
        var intro = _roomEvents.Get<NayruIntroEvent>();
        var database = new NayruIntroEventDatabase();
        intro.BeginNayruAftermath();
        F1Set(intro, "_nayruStage", NayruStage.Script);
        intro.CommandRunner.Start([new CutsceneWaitFramesCommand(database.Commands[0].Source, 2000)]);
        _player.BeginCutsceneControl(owner: intro);
        StepGameplayUpdates(1, Vector2.Zero);
        intro.FinishAftermathRalphDeparture();
        _player.RestoreNativeLinkAfterCutscene(intro);
        var body = _entities.EntityAdapters<ImpaAftermathRoomEntity>().Single();
        NativeScriptInputControl.SetEnabled(_runtimeState, _player, false);
        foreach (var (standard, linked) in new[] { (0x0112, 0x0113), (0x0115, 0x0116) })
        {
            int index = database.ImpaAftermathCommands.ToList().FindIndex(command =>
                command is CutsceneShowTextVariantsCommand variants && variants.StandardTextId == standard);
            body.StartScriptAt(index);
            StepGameplayUpdates(1, Vector2.Zero);
            FailIf(_dialogue.CurrentMessage != DialogueBox.PlainText(database.Text(linked).Message),
                $"Linked Impa aftermath must select TX_${linked:x4} through the original script.");
            _dialogue.Close();
        }
        int branch = database.ImpaAftermathCommands.ToList().FindIndex(command =>
            command is CutsceneMemoryBranchCommand conditional && conditional.Binding == "LinkedGame");
        // Shield $01:$00 uses native flags $0a: grab mode $02 (two hands).
        body.StartScriptAt(branch);
        for (int visit = 0; visit < 12 && (!_dialogue.IsOpen || !_player.IsHoldingItemTwoHands); visit++) StepGameplayUpdates(1, Vector2.Zero);
        FailIf(!_inventory.HasTreasure(TreasureId.Shield) || _inventory.HasTreasure(TreasureId.Sword) ||
            !_player.IsHoldingItemTwoHands || _player.IsHoldingItemOneHand || !_dialogue.IsOpen ||
            !_dialogue.CurrentMessage.Contains("Wooden Shield", StringComparison.Ordinal),
            "Linked impaScript1 must spawn the native TREASURE_SHIELD $01:$00 and its item pose/text.");
        intro.Cancel();
        _dialogue.Close();
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(_player.IsHoldingItemTwoHands || _player.IsHoldingItemOneHand || _player.CutsceneControlled ||
            !_inventory.HasTreasure(TreasureId.Shield) || _saveData.HasGlobalFlag(GlobalFlag.IntroDone),
            "Cancelling the linked gift failed to clean up control/pose or changed persistent grant/completion.");
    }

}
