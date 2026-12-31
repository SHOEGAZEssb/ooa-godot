
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTowerGuardMovementPublicationRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlag40, false);
        _saveData.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlag80, false);
        LoadValidationRoom(1, 0x86);
        _entities.Clear();
        var scrollSeed = _random.CaptureState();
        _player.WarpTo(new(0x18, 0x68), recordSafe: false);
        var scrollRom = new SomariaRom(_saveData, scrollSeed, _currentRoom, 0, 0x18, 0x68);
        scrollRom[0xcc05] = 1;
        scrollRom.InitializeRoomInteractions(); scrollRom.InitializeLinkGameplay();
        _entities.BeginScreenTransition(1, _currentRoom, new Vector2(_currentRoom.Width, 0), _player);
        var scrollGuard = _entities.EntityAdapters<InitialVisitEventOwnedNpcRoomEntity>().Single();
        int scrollIndex = _entities.InteractionSlots.RequireIndex(scrollGuard);
        int scrollAddress = 0xd040 + scrollIndex * 256;
        foreach (var actor in _entities.EntityAdapters<IRoomEntity>().Where(actor => !ReferenceEquals(actor, scrollGuard)).ToArray())
            _entities.RetireEntity(actor);
        for (int i = 0; i < 16; i++)
            if (i != scrollIndex) scrollRom[0xd040 + i * 256] = 0;
        FailIf(!scrollGuard.NativeInitializationPending || scrollRom[scrollAddress + 1] != 0x58 ||
            scrollRom[scrollAddress + 2] != 2 || scrollRom[scrollAddress + 4] != 0,
            "Incoming guard must retain its parsed physical state-zero slot before scrolling.");
        _runtimeState.SetField("wScrollMode", 8); scrollRom[_runtimeState.FieldAddress("wScrollMode")] = 8;
        for (int visit = 0; visit < 2; visit++)
        {
            _entities.DispatchScrollingObjects(_player); scrollRom.AdvanceInteractions();
            var capture = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][scrollIndex];
            FailIf(scrollGuard.NativeInitializationPending || scrollRom[scrollAddress + 4] != 1 ||
                !capture.fields.TryGetValue("state", out var state) || Convert.ToInt32(state) != scrollRom[scrollAddress + 4],
                $"Incoming guard native restricted state-zero visit {visit} differs.");
        }
        _entities.FinishScreenTransition(); _runtimeState.SetField("wScrollMode", 1);
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlag40, true);
            _saveData.SetRoomFlag(1, 0x86, OracleSaveData.RoomFlag80, false);
            LoadValidationRoom(1, 0x86);
            var arrivalGuard = _entities.EntityAdapters<InitialVisitEventOwnedNpcRoomEntity>()
                .Single(actor => actor.Npc.Record is { Id: 0x58, SubId: 2 });
            var linkPosition = new Vector2(0x54, 0x38);
            _player.WarpTo(linkPosition, recordSafe: false);
            _player.ResetLinkInvincibility();
            var arrivalRom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)linkPosition.X, (int)linkPosition.Y) { CompanionDispatchEnabled = true };
            arrivalRom.InitializeLinkGameplay();
            int arrivalSlot = 0xd040 + _entities.InteractionSlots.RequireIndex(arrivalGuard) * 256;
            arrivalRom[arrivalSlot] = 1; arrivalRom[arrivalSlot + 1] = 0x58; arrivalRom[arrivalSlot + 2] = 2;
            arrivalRom.Word(arrivalSlot + 10, (int)(arrivalGuard.Npc.Position.Y * 256));
            arrivalRom.Word(arrivalSlot + 12, (int)(arrivalGuard.Npc.Position.X * 256));
            arrivalRom[0xc886] = 0x40;
            FailIf(!arrivalGuard.NativeInitializationPending || _player.InvincibilityFrames != 0,
                "Guard aftermath must not protect Link before the physical interaction visit.");
            StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                arrivalRom.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter));
            FailIf(arrivalGuard.NativeInitializationPending || arrivalRom[arrivalSlot + 4] != 1 ||
                arrivalRom[0xd02b] != 0x80 || _player.InvincibilityFrames != -128,
                $"Hardhat worker aftermath state-zero must publish protection on its actual visit: ROM={arrivalRom[0xd02b]:x2}, clone={_player.InvincibilityFrames}.");
            var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                .Slots["interaction"][_entities.InteractionSlots.RequireIndex(arrivalGuard)];
            foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != arrivalRom[arrivalSlot + offset],
                    $"Hardhat aftermath actual {field} differs on original state-zero visit.");
        }
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            var database = new BlackTowerEntranceEventDatabase(); var record = database.Record;
            _saveData.SetRoomFlag(record.Group, record.Room, (byte)record.AftermathFlag, false);
            _saveData.SetRoomFlag(record.Group, record.Room, (byte)record.CompleteFlag, false);
            LoadValidationRoom(record.Group, record.Room);
            var owner = _roomEvents.Get<BlackTowerEntranceEvent>();
            var guard = _entities.Entities<NpcCharacter>().Single(npc => npc.Record.Id == 0x58 && npc.Record.SubId == 2);
            F1Retain(_entities.EntityAdapters<IRoomEntity>().Single(actor => ReferenceEquals(actor.Node, guard)));
            guard.SetStatePosition(new(72, 56)); F1Set(owner, "_guardPrecisePosition", new Vector2(72.25f, 56.5f));
            F1Set(owner, "_stage", BlackTowerEntranceEventStage.Aftermath);
            int index = Enumerable.Range(0, database.Aftermath.Count).Single(i => database.Aftermath[i] is CutsceneMoveCommand);
            var move = (CutsceneMoveCommand)database.Aftermath[index];
            FailIf(move.Counter != 0x21 || move.Angle != 8 || record.MoveSpeed != 0x14,
                "scriptHelper.s hardhatWorkerSubid02Script must retain SPEED_080/moveright$21.");
            var runner = SomariaPrivate<CutsceneCommandRunner>(owner, "_runner");
            runner.Start(database.Aftermath, index); runner.SetInitialMotionRegisters(move.ActorId, 0x14, 8);
            runner.AdvanceFrame(); // declare the post-setup counter2=$21 boundary; setup does not move.
            _player.WarpTo(new(40, 104)); _player.BeginCutsceneControl(owner: owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 104) { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay(); native[0xcc8a] = 1;
            int at = 0xd040 + _entities.InteractionSlot(guard) * 256;
            native[at] = 1; native[at + 1] = 0x58; native[at + 2] = 2; native[at + 4] = 1;
            native[at + 7] = 0x21; native[at + 9] = 8; native[at + 0x10] = 0x14;
            native[at + 0x20] = 0x7f; native[at + 0x38] = 1;
            native.Word(at + 10, 0x3880); native.Word(at + 12, 0x4840);
            byte[] observed = new byte[4], expected = new byte[4], sentinel = [0xa5, 0x5a, 0x3c, 0xc3];
            int traceVisits = 0, motionVisits = 0, update = 0;
            _roomEvents.CommandTraceSink = new MovementCommandScratchTrace(entry =>
            {
                if (entry.Source != move.Source) return;
                traceVisits++;
                for (int i = 0; i < 4; i++) observed[i] = _runtimeState.ReadWramByte(0xcec0 + i);
            });
            void Seed()
            {
                for (int i = 0; i < 4; i++) { _runtimeState.SetWramByte(0xcec0 + i, sentinel[i]); native[0xcec0 + i] = sentinel[i]; }
            }
            void Step(int count, bool paused = false) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterInteractions: () =>
                {
                    for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i];
                }); update++;
                FailIf(runner.Counter != native[at + 7] || guard.Position != new Vector2(native[at + 13], native[at + 11]) ||
                    SomariaPrivate<Vector2>(owner, "_guardPrecisePosition") != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f),
                    $"Tower guard visit={update}: source script counter2/precise position differs.");
                if (!paused)
                {
                    FailIf(traceVisits != 1 || !observed.SequenceEqual(expected),
                        $"Tower guard visit={update}: script movement must publish native scratch before later consumers; setup/zero visits preserve it.");
                    if (runner.Counter != 0) motionVisits++;
                }
                else FailIf(traceVisits != 0, "Ordinary active text must retain the guard's script/movement counters.");
                traceVisits = 0; Seed();
            });
            Seed(); Step(8);
            _dialogue.ShowMessage("Tower guard movement pause.", _player.Position.Y); native[0xcba0] = 1;
            Step(3, true); _dialogue.Close(); native[0xcba0] = 0;
            Step(25);
            FailIf(motionVisits != 32 || runner.Counter != 0 || guard.Position != new Vector2(88, 56),
                $"Native moveright$21 must execute exactly32 half-pixel steps and retain the fractional endpoint: visits={motionVisits}, counter={runner.Counter}, guard={guard.Position}, precise={SomariaPrivate<Vector2>(owner, "_guardPrecisePosition")}.");
            _roomEvents.CommandTraceSink = null; owner.Cancel(); _entities.Clear();
        }
    }
}
