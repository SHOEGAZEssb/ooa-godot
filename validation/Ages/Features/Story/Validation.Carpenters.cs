
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom025Carpenters()
    {
        CarpenterEvent quest = _roomEvents.Get<CarpenterEvent>();
        CarpenterDatabase data = quest.Database;
        _saveData.SetLinkedGame(false);
        foreach (string flag in new[] { "bridge-flag", "flute-flag", "talked-flag", "zelda-flag" })
            _saveData.SetGlobalFlag(data.Constant(flag), false);
        _runtimeState.SetWramByte(data.Constant("state-address"), 0);
        _runtimeState.SetWramByte(data.Constant("found-address"), 0);

        void Enter()
        {
            LoadValidationRoom(0, 0x25);
            _player.WarpTo(new Vector2(0x78, 0x68), recordSafe: false);
        }
        NpcCharacter Actor(int subid) => _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x9a && n.Record.SubId == subid);
        string Text(int id) => DialogueBox.PlainText(data.Commands.OfType<CutsceneShowTextCommand>().First(c => c.TextId == id).Message);
        void AwaitText(int id)
        {
            for (int i = 0; i < 1200 && !_dialogue.IsOpen; i++) StepRoomEventFrames(1);
            FailIf(!_dialogue.IsOpen || _dialogue.CurrentMessage != Text(id),
                $"Room $0:$25 expected TX_{id:x4}, got '{_dialogue.CurrentMessage}'.");
        }
        void Talk(int id)
        {
            StepRoomEventFrames(2);
            FailIf(!quest.TryInteractNpc(Actor(0)), "Head carpenter did not accept the registered A-button interaction.");
            AwaitText(id);
        }

        Enter();
        var blocker = Actor(1);
        FailIf(blocker.Visible ||
            !_entities.EntityAdapters<CarpenterRoomEntity>().Select(n => n.Npc.Record.SubId).SequenceEqual(new[] { 0, 1, 2, 3, 4 }) ||
            !Actor(0).Active || !Actor(1).Active || Actor(2).Active || Actor(3).Active || Actor(4).Active,
            "Room $0:$25 must reserve all five source slots before admitting their state-zero graphics.");
        StepRoomEventFrames(1);
        // carpenter.s @initialize writes visiblec2. The blocker has no
        // later interactionAnimateAsNpc call to reveal its sprite.
        FailIf(!blocker.Visible || !blocker.IsVisibleInTree() || blocker.ZIndex != 9 || blocker.CurrentAnimationOpaquePixels == 0 ||
            Actor(0).Record.Palette != 3 || blocker.Record.Palette != 0 ||
            Actor(0).CurrentScriptAnimationSource != data.Script(0).Animation ||
            blocker.CurrentScriptAnimationSource != data.Script(1).Animation ||
            _rooms.CurrentRoom.GetMetatile(new Vector2(0x58, 0x58)) != 0 ||
            _rooms.CurrentRoom.GetTerrainInfo(new Vector2(0x58, 0x58)).Collision != 0x0f,
            "Room $0:$25 failed to publish admitted carpenter graphics or blocker tile during state zero.");
        StepGameplayUpdates(8,Vector2.Zero,batched:true);
        FailIf(!Actor(1).Visible||Actor(1).ZIndex!=9,
            "Room $0:$25 carpenter blocker $9a:$01 did not retain visiblec2 through batched gameplay updates.");
        Talk(0x2301);
        StepRoomEventFrames(16);
        FailIf(!Actor(1).Visible,"Room $0:$25 carpenter blocker $9a:$01 disappeared during TX_2301.");
        FailIf(quest.SearchState != 0, "Head carpenter's script advanced during dialogue.");
        FailIf(_saveData.HasGlobalFlag(data.Constant("talked-flag")), "Head carpenter wrote TALKED_TO_HEAD_CARPENTER before TX_2301 closed.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(!_saveData.HasGlobalFlag(data.Constant("talked-flag")) || quest.SearchState != 0,
            "Head carpenter's pre-flute talk did not write its flag while retaining search state $00.");

        _saveData.SetGlobalFlag(data.Constant("flute-flag"));
        Talk(0x2302);
        FailIf(!_dialogue.ChoiceActive, "TX_2302 is not a choice.");
        _dialogue.SubmitChoiceForValidation(1);
        AwaitText(0x2303);
        _dialogue.Close();
        StepRoomEventFrames(2);
        FailIf(quest.SearchState != 0, "Refusing the carpenter search started it.");
        Talk(0x2302);
        _dialogue.SubmitChoiceForValidation(0);
        AwaitText(0x2304);
        FailIf(!_dialogue.ChoiceActive || !Text(0x2304).Contains(Text(0x2305), StringComparison.Ordinal),
            "Unterminated TX_2304 did not fall through into TX_2305 and its explanation choice.");
        // TX_2304's explicit newline is the sole separator at the physical
        // fallthrough: the fourth rendered line must begin TX_2305 directly.
        FailIf(_dialogue.GlyphCodeForValidation(0, 2, 0) != 'b' ||
            _dialogue.GlyphCodeForValidation(0, 3, 0) != 'I' ||
            _dialogue.GlyphCodeForValidation(0, 4, 0) != 'a',
            "TX_2304 -> TX_2305 inserted an empty line between 'be off, then!' and 'If you can get'.");
        _dialogue.SubmitChoiceForValidation(1);
        AwaitText(0x2305);
        _dialogue.SubmitChoiceForValidation(1);
        AwaitText(0x2305);
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(2);
        FailIf(quest.SearchState != 1 || _player.CutsceneControlled,
            "Finishing the repeatable explanation did not set transient search state $01 and return control.");
        Talk(0x2306);
        _dialogue.Close();

        // every proper subset of the returned bits shows only those carpenters.
        foreach (int mask in new[] { 0x04, 0x08, 0x10, 0x0c, 0x14, 0x18 })
        {
            _runtimeState.SetWramByte(data.Constant("found-address"), (byte)mask);
            Enter();
            FailIf(Actor(1).Visible,
                $"Room $0:$25 carpenter blocker must remain hidden before its state-zero visit with found mask ${mask:x2}.");
            for (int subid = 2; subid <= 4; subid++)
                FailIf(Actor(subid).Active != ((mask & (1 << subid)) != 0),
                    $"Room $0:$25 returned carpenter ${subid:x2} mismatched found mask ${mask:x2}.");
            StepRoomEventFrames(2);
            FailIf(!Actor(1).Visible || Actor(1).ZIndex != 9,
                $"Room $0:$25 carpenter blocker was hidden after admission with found mask ${mask:x2}.");
            int returned = Enumerable.Range(2, 3).First(s => (mask & (1 << s)) != 0);
            FailIf(!quest.TryInteractNpc(Actor(returned)), "Returned carpenter was not A-sensitive.");
            AwaitText(0x2310);
            int talkFrame = Actor(returned).CurrentAnimationFrame;
            StepRoomEventFrames(16);
            FailIf(Actor(returned).CurrentAnimationFrame == talkFrame || quest.SearchState != 1,
                "Carpenter enabled bit 7 did not animate during dialogue while its script remained frozen.");
            _dialogue.Close();
            StepRoomEventFrames(2);
            FailIf(Actor(returned).CurrentScriptAnimationSource != data.Script(returned).Animation || quest.BlocksGameplay,
                "Returned carpenter did not restore animation $02 after TX_2310.");
        }

        _saveData.SetLinkedGame(true);
        Enter();
        FailIf(_entities.Entities<NpcCharacter>().Any(n => n.Active) || quest.HasState ||
            _rooms.CurrentRoom.GetMetatile(new Vector2(0x58, 0x58)) == 0,
            "Linked-game carpenters or their tile blocker initialized before Zelda's ring flag.");
        _saveData.SetGlobalFlag(data.Constant("zelda-flag"));
        Enter();
        FailIf(!Actor(0).Active || !Actor(1).Active, "Zelda's ring flag did not admit linked-game carpenters.");
        _saveData.SetLinkedGame(false);

        _runtimeState.SetWramByte(data.Constant("found-address"), 0x1c);
        Enter();
        FailIf(Actor(0).Position != new Vector2(0x58, 0x68) ||
            !_entities.EntityAdapters<CarpenterRoomEntity>().Select(n => n.ScriptSubid).SequenceEqual(new[] { 5, 1, 6, 7, 8 }),
            "Finding all three carpenters did not select native bridge-build subids $05/$01/$06/$07/$08.");
        var trace = new ValidationCutsceneTrace();
        int bridgeSounds = _sound.PlayRequestsFor(data.Constant("bridge-sound"));
        _roomEvents.CommandTraceSink = trace;
        StepRoomEventFrames(1);
        FailIf(quest.BlocksGameplay || quest.MenusDisabled || Actor(0).ScriptDrawOffset.Y != 0,
            "Bridge state zero must initialize its physical slots before executing the script.");
        StepRoomEventFrames(1);
        FailIf(!quest.BlocksGameplay || !quest.MenusDisabled || _player.CutsceneControlled || Actor(0).ScriptDrawOffset.Y != 0 ||
            _runtimeState.ReadField("wDisabledObjects") != 0x81 || _runtimeState.ReadField("wMenuDisabled") != 0x80,
            "Bridge build did not disable input at callscript while deferring the jump until the next update.");
        StepRoomEventFrames(1);
        FailIf(Actor(0).ScriptDrawOffset.Y != 0, "setzspeed moved the carpenter before the next native gravity update.");
        StepRoomEventFrames(1);
        FailIf(Actor(0).ScriptDrawOffset.Y != -2, "Carpenter jump did not apply source -$0200 Z speed on its first native update.");
        AwaitText(0x230a);
        FailIf(quest.SearchState != 1, "Bridge signal $02 was written before TX_230a closed.");
        _dialogue.Close();
        AwaitText(0x2311);
        _dialogue.Close();
        var columns = new List<int>();
        var columnFrames = new List<int>();
        int previousState = quest.SearchState;
        for (int frame = 0; frame < 1600 && quest.HasState; frame++)
        {
            if (_dialogue.IsOpen) _dialogue.Close();
            StepRoomEventFrames(1);
            int state = quest.SearchState;
            if (state != previousState && state is >= 4 and <= 6)
            {
                int column = 6 - state;
                columns.Add(column);
                columnFrames.Add(frame);
                FailIf(_rooms.CurrentRoom.GetMetatile(new Vector2(column * 16 + 8, 0x58)) != 0x1d ||
                    _rooms.CurrentRoom.GetMetatile(new Vector2(column * 16 + 8, 0x68)) != 0x1e,
                    $"Carpenter bridge column ${column:x2} did not atomically install top/bottom tiles at signal ${state:x2}.");
            }
            previousState = state;
        }
        FailIf(quest.HasState || quest.BlocksGameplay || quest.MenusDisabled || _player.CutsceneControlled ||
            !_saveData.HasGlobalFlag(data.Constant("bridge-flag")) || quest.SearchState != 0x0b ||
            !columns.SequenceEqual(new[] { 2, 1, 0 }) || _entities.Entities<NpcCharacter>().Any(n => n.Active) ||
            _rooms.CurrentRoom.GetMetatile(new Vector2(0x58, 0x58)) != 0x3a,
            "Carpenter sequence stalled or lost bridge-column order, blocker removal, departure, persistent completion, or input release.");
        FailIf(!trace.Observations.Where(o => o.Observation == "Dialogue").Select(o => o.Value)
                .SequenceEqual(new[] { 0x230a, 0x2311, 0x2312, 0x230b, 0x2311 }),
            "Room $0:$25 bridge-build dialogue did not preserve the independently scheduled actor order.");
        int buildCommands = trace.Entries.Count(e => e.Phase == CutsceneCommandTracePhase.Started &&
            data.Commands[e.Source.CommandIndex] is CutsceneNativeCommand native &&
            native.Handler.StartsWith("BuildColumn:", StringComparison.Ordinal));
        // Native counter1 waits are spent in the actor handler before command dispatch;
        // measure real room updates, not the interpreter's dispatch-only trace index.
        FailIf(buildCommands != 3 || columnFrames.Count != 3 || columnFrames[1] - columnFrames[0] != 107 ||
            columnFrames[2] - columnFrames[1] != 107 ||
            _sound.PlayRequestsFor(data.Constant("bridge-sound")) - bridgeSounds != 3,
            "Carpenter columns lost the source $10 movement counter, 90-update waits, asm15 carry, or one sound per column: " +
            $"updates=[{string.Join(",", columnFrames)}], sounds={_sound.PlayRequestsFor(data.Constant("bridge-sound")) - bridgeSounds}.");
        _roomEvents.CommandTraceSink = null;
        Enter();
        FailIf(quest.HasState || _entities.Entities<NpcCharacter>().Any(n => n.Active),
            "Completed bridge carpenters respawned on room re-entry.");
        for (int x = 0; x < 3; x++)
            FailIf(_rooms.CurrentRoom.GetMetatile(new Vector2(x * 16 + 8, 0x58)) != 0x1d ||
                _rooms.CurrentRoom.GetMetatile(new Vector2(x * 16 + 8, 0x68)) != 0x1e,
                "GLOBALFLAG_SYMMETRY_BRIDGE_BUILT did not reconstruct the completed bridge.");

        // cancelling a partially played cutscene releases control, without saving completion.
        _saveData.SetGlobalFlag(data.Constant("bridge-flag"), false);
        Enter();
        StepRoomEventFrames(3);
        FailIf(!quest.BlocksGameplay, "Carpenter cancellation fixture did not acquire input.");
        LoadValidationRoom(0, 0x24);
        FailIf(quest.HasState || _player.CutsceneControlled || _saveData.HasGlobalFlag(data.Constant("bridge-flag")),
            "Leaving the carpenter cutscene leaked control or persisted an incomplete bridge.");
        _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x25);
        var incomingBlocker = _entities.EntityAdapters<CarpenterRoomEntity>().Single(actor => actor.Npc.Record.SubId == 1);
        FailIf(incomingBlocker.Npc.Visible || !incomingBlocker.NativeInitializationPending,
            "Room $0:$25 incoming blocker must remain pending until its physical scroll visit.");
        NpcCharacter incoming = Actor(0);
        var incomingAdapter = _entities.EntityAdapters<CarpenterRoomEntity>().Single(actor => ReferenceEquals(actor.Npc, incoming));
        // carpenter.s installs enabled bit 7 during state zero. The same native
        // restricted interaction pass keeps the actor's script and animation
        // running while its room scroll is active.
        StepRoomEventFrames(1);
        FailIf(!incomingBlocker.Npc.Visible || incomingBlocker.NativeInitializationPending ||
            _rooms.CurrentRoom.GetMetatile(new Vector2(0x58,0x58)) != 0,
            "Room $0:$25 blocker must publish visibility and its logical tile during state-zero scroll admission.");
        StepRoomEventFrames(2);
        FailIf((incomingAdapter.NativeSlot[0x40] & 0x80) == 0 || !quest.BlocksGameplay,
            "Room $0:$25 incoming native carpenter must admit its always-update script during scrolling.");
        StepRoomEventFrames(57);
        FailIf(!quest.BlocksGameplay || !incoming.Active,
            "Room $0:$25 incoming carpenter lost its script or slot before the scroll completed.");
        _transitions.UpdateScroll(1.0);
        StepRoomEventFrames(1);
        FailIf(!quest.BlocksGameplay, "Room $0:$25 carpenter event did not retain control after the scroll completed.");
        LoadValidationRoom(0, 0x24);
        ValidateCarpenterFacing();
        GD.Print("Validated room 0:25 carpenter search choices, linked gating, all returned masks, source-ordered bridge scripts/jumps/columns/departures, dialogue animation, completion, re-entry, scrolling, and cancellation.");
    }

    [Godot.IgnoreMember]
    private void ValidateCarpenterFacing()
    {
        ReinitializeGameplayForValidation();
        LoadValidationRoom(0, 0x25);
        CarpenterEvent quest = _roomEvents.Get<CarpenterEvent>();
        quest.Cancel();
        CarpenterDatabase data = quest.Database;
        // interaction9aAnimations $00..$03 -> $5a468/$5a5a6/$5a60c/$5a653;
        // OAM pointers $502f8/$50325, $50388/$503d0, $5020e/$502a7,
        // $5037f/$503b5. These literals are traced independently of the importer.
        string[] facing =
        [
            "16@8,0,4,0;8,8,6,0|16@8,0,6,32;8,8,4,32",
            "16@8,0,10,32;8,8,8,32|16@8,0,14,32;8,8,12,32",
            "16@8,0,0,0;8,8,2,0|16@8,0,2,32;8,8,0,32",
            "16@8,0,8,0;8,8,10,0|16@8,0,12,0;8,8,14,0"
        ];
        for (int direction = 0; direction < 4; direction++)
            FailIf(data.FacingAnimation(direction) != facing[direction],
                $"Carpenter animation ${direction:x2} lost source OAM/duration/flip data.");
        bool rejected = false;
        try { _ = data.FacingAnimation(4); }
        catch (InvalidOperationException error) { rejected = error.Message.Contains("$9a", StringComparison.Ordinal); }
        FailIf(!rejected, "Carpenter missing-direction diagnostic lost source identity.");

        // no executable movement commands remain in this fixture, and every
        // unrelated command is reversed. Native facing must use graphics data.
        var commands = typeof(CarpenterDatabase).GetField("<Commands>k__BackingField",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        commands.SetValue(data, data.Commands.Where(c => c is not CutsceneMoveCommand).Reverse().ToArray());
        (Vector2 Delta, int Direction)[] targets =
        [
            (new(0, -32), 0), (new(32, 0), 1), (new(0, 32), 2), (new(-32, 0), 3),
            // bank0 objectGetRelativeAngle: max=31 gives threshold=6, so
            // min=24/25 straddles bands 3/4 before (angle+$04)&$18.
            (new(24, -31), 0), (new(25, -31), 1),
            (new(31, 24), 1), (new(31, 25), 2),
            (new(-24, 31), 2), (new(-25, 31), 3),
            (new(-31, -24), 3), (new(-31, -25), 0)
        ];
        var records = new NpcDatabase(AgesGameContent.AssetRoot).AllRecords.Where(r => r.Id == 0x9a && (r.SubId & 0x0f) <= 4).ToArray();
        foreach (NpcRecord record in records)
        {
            var npc = new NpcCharacter();
            AddChild(npc);
            try
            {
                npc.Initialize(record, AgesGameContent.AssetRoot);
                var entity = new CarpenterRoomEntity(npc, data, _runtimeState, _saveData, _currentRoom, 0);
                npc.SetActive(true);
                npc.SetStatePosition(new Vector2(80, 64));
                var host = new CarpenterScriptHost(quest, entity);
                foreach (var target in targets)
                {
                    _player.WarpTo(npc.Position + target.Delta, recordSafe: false);
                    host.RunNativeHandler("FaceLink");
                    FailIf(npc.CurrentScriptAnimationSource != facing[target.Direction] ||
                        npc.CurrentAnimationFrame != 0 || NpcAnimationTicks(npc) != 0 || npc.CurrentAnimationOpaquePixels == 0,
                        $"Carpenter $9a:${record.SubId:x2} facing {target.Delta} lost quantization/OAM/reset.");
                    npc.AdvanceAnimationUpdates(19);
                    host.RunNativeHandler("FaceLink");
                    FailIf(npc.CurrentAnimationFrame != 0 || NpcAnimationTicks(npc) != 0,
                        "turnToFaceLink failed to restart an unchanged directional animation.");
                }
            }
            finally { npc.Free(); }
        }
        // publish a real landed Scent Seed in the item pass; FaceLink must
        // prefer it even when Link is on the opposite side of the carpenter.
        NpcCharacter actor = _entities.Entities<NpcCharacter>().First(n => n.Record.Id == 0x9a && n.Record.SubId == 0);
        actor.SetStatePosition(new Vector2(80, 88));
        _player.WarpTo(new Vector2(120, 88), recordSafe: false);
        var actorEntity = _entities.EntityAdapters<CarpenterRoomEntity>().Single(e => ReferenceEquals(e.Npc, actor));
        var scentHost = new CarpenterScriptHost(quest, actorEntity);
        SeedRecord scent = new SeedSatchelDatabase(AgesGameContent.AssetRoot).Scent;
        EmberSeedEffect lure = _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(
            new Vector2(48, 98), Vector2I.Up, scent, _activeGroup));
        StepGameplayUpdates(10, Vector2.Zero);
        FailIf(lure.ScentTarget != new Vector2(48, 88), "Carpenter scent fixture did not publish a landed target.");
        scentHost.RunNativeHandler("FaceLink");
        FailIf(actor.CurrentScriptAnimationSource != facing[3], "Carpenter FaceLink ignored scent-target priority over Link.");
        GD.Print("Validated carpenter facing for every affected placement: four directions, angle boundaries, exact OAM/reset, scent priority, and independence from executable movement commands.");
    }
}
