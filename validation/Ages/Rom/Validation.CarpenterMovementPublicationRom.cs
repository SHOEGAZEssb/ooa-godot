
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCarpenterExitControllerRom()
    {
        foreach (bool linked in new[] { false, true })
        foreach (bool zelda in new[] { false, true })
        foreach (bool bridge in new[] { false, true })
        foreach (int mode in new[] { 1, 8 })
        {
            ReinitializeGameplayForValidation();
            var data = _roomEvents.Get<CarpenterEvent>().Database;
            _saveData.SetLinkedGame(linked);
            _saveData.SetGlobalFlag(data.Constant("zelda-flag"), zelda);
            _saveData.SetGlobalFlag(data.Constant("bridge-flag"), bridge);
            LoadValidationRoom(0, data.Constant("search-exit-room"));
            var actor = _entities.EntityAdapters<CarpenterExitRoomEntity>().Single();
            int address = 0xd040 + _entities.InteractionSlots.RequireIndex(actor) * 256;
            var native = new BraceletRom(_currentRoom, _player.Position, 2, 0xff);
            native.LoadSave(_saveData);
            native.SetNativeByte(_runtimeState.FieldAddress("wIsLinkedGame"), linked ? (byte)1 : (byte)0);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveGroup"), 0);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveRoom"), (byte)_currentRoom.Id);
            native.SetNativeByte(_runtimeState.FieldAddress("wScrollMode"), (byte)mode);
            _runtimeState.SetField("wScrollMode", (byte)mode);
            native.SetNativeByte(data.Constant("state-address"), 1);
            _runtimeState.SetWramByte(data.Constant("state-address"), 1);
            for (int i = 0; i < 64; i++)
                native.SetNativeByte(address + i, _runtimeState.ReadWramByte(address + i));
            FailIf(native.ReadNativeByte(address) != 1 ||
                native.ReadNativeByte(address + 1) != 0x9a ||
                native.ReadNativeByte(address + 2) != 0xff ||
                native.ReadNativeByte(address + 4) != 0,
                "Carpenter $9a:$ff must allocate before its state-zero gate.");
            for (int visit = 0; visit < 2; visit++)
            {
                native.AdvanceInteractions(_entities.FrameCounter + visit);
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter + visit, lcdDisabled: true);
                bool live = native.ReadNativeByte(address) != 0;
                FailIf(live != (!bridge && (!linked || zelda)) ||
                    live != (_entities.InteractionSlots.Resolve((address >> 8) - 0xd0) == actor) ||
                    live && Enumerable.Range(0, 64).Any(i =>
                        native.ReadNativeByte(address + i) != _runtimeState.ReadWramByte(address + i)),
                    $"Carpenter $9a:$ff state-zero visit {visit}: linked={linked}, Zelda={zelda}, bridge={bridge}, scroll={mode:x2}, native live={live}.");
            }
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateCarpenterWorkerAdmissionRom()
    {
        foreach (var (linked, zelda, bridge, found) in new[]
        {
            (false, false, false, 0), (false, false, false, 4),
            (false, false, false, 0x1c), (false, false, true, 0),
            (true, false, false, 0), (true, true, false, 8)
        })
        {
            ReinitializeGameplayForValidation();
            var data = _roomEvents.Get<CarpenterEvent>().Database;
            _saveData.SetLinkedGame(linked);
            _saveData.SetGlobalFlag(data.Constant("zelda-flag"), zelda);
            _saveData.SetGlobalFlag(data.Constant("bridge-flag"), bridge);
            _runtimeState.SetWramByte(data.Constant("found-address"), (byte)found);
            LoadValidationRoom(0, 0x25);
            var actors = _entities.EntityAdapters<CarpenterRoomEntity>().ToArray();
            FailIf(actors.Length != 5, "All five carpenter placements must exist before state-zero admission.");
            var native = new BraceletRom(_currentRoom, _player.Position, 2, 0xff);
            native.LoadSave(_saveData);
            native.SetNativeByte(_runtimeState.FieldAddress("wIsLinkedGame"), linked ? (byte)1 : (byte)0);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveGroup"), 0);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveRoom"), 0x25);
            native.SetNativeByte(_runtimeState.FieldAddress("wScrollMode"), 1);
            native.SetNativeByte(data.Constant("found-address"), (byte)found);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(0, 0x25));
            int[] addresses = actors.Select(actor => 0xd040 + _entities.InteractionSlots.RequireIndex(actor) * 256).ToArray();
            for (int i = 0; i < addresses.Length; i++)
            {
                int address = addresses[i];
                FailIf(native.ReadNativeByte(address) != 1 || native.ReadNativeByte(address + 1) != 0x9a ||
                    native.ReadNativeByte(address + 2) != i || native.ReadNativeByte(address + 4) != 0 ||
                    Enumerable.Range(0, 64).Any(offset =>
                        native.ReadNativeByte(address + offset) != _runtimeState.ReadWramByte(address + offset)),
                    $"Carpenter source-order allocation differs for subid ${i:x2}, slot ${address:x4}.");
            }

            byte header = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.Carpenter, 0);
            int headerAddress = _runtimeState.FieldAddress("wLoadedObjectGfx");
            bool CloneResident() => Enumerable.Range(0, 8).Any(slot =>
                _runtimeState.ReadWramByte(headerAddress + slot * 2) == header);
            bool before = CloneResident();
            var blocker = actors.Single(actor => actor.Npc.BaseRecord.SubId == 1).Npc;
            int packed = _currentRoom.GetPackedPosition(blocker.Position);
            FailIf(blocker.Visible || _currentRoom.GetMetatile(blocker.Position) != native[0xcf00 + packed] ||
                _currentRoom.GetTerrainInfo(blocker.Position).Collision != native[0xce00 + packed],
                "Carpenter blocker must not publish tile or visibility before its native slot visit.");
            native.AdvanceInteractions(_entities.FrameCounter);
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            bool global = !bridge && (!linked || zelda);
            for (int i = 0; i < addresses.Length; i++)
            {
                bool shouldLive = global && (i < 2 || (found & (1 << i)) != 0);
                bool romLive = native.ReadNativeByte(addresses[i]) != 0;
                bool cloneLive = _entities.InteractionSlots.Resolve((addresses[i] >> 8) - 0xd0) == actors[i];
                FailIf(romLive != shouldLive || romLive != cloneLive,
                    $"Carpenter ${i:x2} state-zero: linked={linked}, Zelda={zelda}, bridge={bridge}, found=${found:x2}, native={romLive}, clone={cloneLive}.");
            }
            FailIf(_currentRoom.GetMetatile(blocker.Position) != native[0xcf00 + packed] ||
                _currentRoom.GetTerrainInfo(blocker.Position).Collision != native[0xce00 + packed] ||
                global && !blocker.Visible,
                "Carpenter blocker must publish native collision and visibility only for admitted state zero.");
            FailIf(CloneResident() != (before || global),
                "Carpenter graphics must load before rejecting a worker, but after the bridge and linked-Zelda gates.");
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateCarpenterBridgeInitialScriptRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetLinkedGame(false);
            var data = _roomEvents.Get<CarpenterEvent>().Database;
            _saveData.SetGlobalFlag(data.Constant("bridge-flag"), false);
            _runtimeState.SetWramByte(data.Constant("found-address"), 0x1c);
            LoadValidationRoom(0, 0x25);
            _player.WarpTo(new(136, 72));
            var native = new BraceletRom(_currentRoom, _player.Position, 2, 0xff);
            native.LoadSave(_saveData);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveGroup"), 0);
            native.SetNativeByte(_runtimeState.FieldAddress("wActiveRoom"), 0x25);
            native.SetNativeByte(_runtimeState.FieldAddress("wScrollMode"), 1);
            native.SetNativeByte(data.Constant("found-address"), 0x1c);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(0, 0x25));
            var actors = _entities.EntityAdapters<CarpenterRoomEntity>().ToArray();
            int[] slots = actors.Select(_entities.InteractionSlots.RequireIndex).ToArray();
            int visit = 0;
            void Compare()
            {
                native.AdvanceInteractions(_entities.FrameCounter);
                visit++;
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
                foreach (int slot in slots)
                {
                    int at = 0xd040 + slot * 256;
                    var state = captured[slot];
                    FailIf(state.occupied != true || native[at] == 0, $"Carpenter bridge visit {visit}: required actor slot ${at:x4} is missing.");
                    foreach (var (name, value) in new (string, int)[]
                    {
                        ("enabled", native[at]), ("id", native[at + 1]), ("subid", native[at + 2]),
                        ("state", native[at + 4]), ("substate", native[at + 5]), ("counter1", native[at + 6]),
                        ("counter2", native[at + 7]), ("angle", native[at + 9]), ("speed", native[at + 16]),
                        ("x_fixed", native.Word(at + 12)), ("y_fixed", native.Word(at + 10)),
                        ("z_fixed", unchecked((short)native.Word(at + 14))), ("visible_flags", native[at + 0x1a]),
                        ("anim_counter", native[at + 0x20]), ("anim_parameter", native[at + 0x21])
                    })
                        FailIf(!state.fields.TryGetValue(name, out object? actual) || Convert.ToInt32(actual) != value,
                            $"Carpenter bridge visit {visit}: slot ${at:x4} {name} differs: {state.fields.GetValueOrDefault(name)}/{value}.");
                }
                FailIf(_dialogue.IsOpen != (native[0xcba0] != 0),
                    $"Carpenter bridge visit {visit}: first textbox must open on the native script visit.");
                FailIf(_runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                    _runtimeState.ReadField("wMenuDisabled") != native[0xcc02],
                    $"Carpenter bridge visit {visit}: native input/menu lock must be published on the same actor visit.");
            }
            for (int wait = 0; wait < 40 && !_dialogue.IsOpen; wait++)
                StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
            FailIf(!_dialogue.IsOpen, "All three returned workers and their boss must begin the imported bridge script normally.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateCarpenterScriptPublicationRom()
    {
        ValidateCarpenterBridgeInitialScriptRom();
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); _saveData.SetLinkedGame(false);
            var owner = _roomEvents.Get<CarpenterEvent>(); var data = owner.Database;
            _saveData.SetGlobalFlag(data.Constant("bridge-flag"), false);
            _runtimeState.SetWramByte(data.Constant("found-address"), 0x1c);
            LoadValidationRoom(0, 0x25); _player.WarpTo(new(120, 104));
            var actors = SomariaPrivate<List<CarpenterScriptHost>>(owner, "_actors");
            CarpenterScriptHost? activeHost = null;
            // preserve each existing native callback and scheduler order;
            // observe which lane owns a shared subroutine's trace in validation.
            var scheduler = SomariaPrivate<CutsceneCommandLaneScheduler>(owner, "_lanes");
            var lanes = (System.Collections.IList)SomariaPrivate<object>(scheduler, "_lanes");
            var namedLanes = (System.Collections.IDictionary)SomariaPrivate<object>(scheduler, "_byName");
            for (int i = 0; i < lanes.Count; i++)
            {
                object original = lanes[i]!; Type type = original.GetType();
                var runner = (CutsceneCommandRunner)type.GetProperty("Runner")!.GetValue(original)!;
                var before = (Action?)type.GetProperty("BeforeAdvance")!.GetValue(original);
                var host = actors.Single(actor => ReferenceEquals(actor.Runner, runner));
                Action observed = () => { activeHost = host; before?.Invoke(); };
                string laneName = (string)type.GetProperty("Name")!.GetValue(original)!;
                object instrumented = Activator.CreateInstance(type, laneName, runner, observed)!;
                lanes[i] = instrumented;
                namedLanes[laneName] = instrumented;
            }
            var trace = new ScriptMovementPublicationTrace(_runtimeState, source =>
            {
                var command = data.Commands[source.CommandIndex];
                if (command is not (CutsceneMoveCommand or CutsceneApplySpeedCommand)) return null;
                var host = activeHost ?? throw new InvalidOperationException("Carpenter trace has no active scheduler lane.");
                int angle = command is CutsceneMoveCommand cardinal ? cardinal.Angle : host.Runner.ActorAngle("Carpenter");
                return (host.Runner.ActorSpeed("Carpenter"), angle, host.Npc.Position);
            }, () => activeHost!);
            _roomEvents.CommandTraceSink = trace;
            int textHold = 0;
            for (int limit = 0; owner.HasState && limit < 2000; limit += 2)
                StepGameplayUpdates(2, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    if (_dialogue.IsOpen && ++textHold >= 3) { _dialogue.Close(); textHold = 0; }
                });
            FailIf(owner.HasState || owner.BlocksGameplay || owner.MenusDisabled ||
                !_saveData.HasGlobalFlag(data.Constant("bridge-flag")) || trace.Visited.Count != 20,
                $"Carpenter bridge: actual gameplay reached {trace.Visited.Count}/20 source motions or retained control.");
            _roomEvents.CommandTraceSink = null;
            LoadValidationRoom(0, 0x25);
            FailIf(owner.HasState || _entities.Entities<NpcCharacter>().Any(npc => npc.Active), "Completed bridge actors must remain suppressed on re-entry.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateCarpenterDeparturePublicationRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool lastWorker in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); _saveData.SetLinkedGame(false);
            var owner = _roomEvents.Get<CarpenterEvent>(); var data = owner.Database;
            _saveData.SetGlobalFlag(data.Constant("bridge-flag"), false);
            _runtimeState.SetWramByte(data.Constant("found-address"), 4);
            LoadValidationRoom(0, 0x25); _player.WarpTo(new(120, 104));
            var actors = SomariaPrivate<List<CarpenterScriptHost>>(owner, "_actors");
            var host = actors.Single(actor => actor.Npc.Record.SubId == 2);
            foreach (var actor in actors) actor.Runner.Clear();
            actors.RemoveAll(actor => !ReferenceEquals(actor, host)); F1Set(owner, "_blocker", null!);
            var adapter = _entities.EntityAdapters<CarpenterRoomEntity>().Single(actor => ReferenceEquals(actor.Npc, host.Npc));
            F1Retain(adapter); host.Npc.SetStatePosition(new(8, 56));
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            host.WriteObjectByte("Carpenter", 0x44, 2); owner.SetInputEnabled(false); owner.SetMenuEnabled(false);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 120, 104) { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay(); int at = 0xd040 + _entities.InteractionSlot(host.Npc) * 256;
            native[0xcfd1] = 4; native[at] = 1; native[at + 1] = 0x9a; native[at + 2] = 2;
            native[at + 11] = 56; native[at + 13] = 8;
            native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter); native[at + 4] = 2;
            native[0xcc8a] = 0x81; native[0xcc02] = 1;
            byte previousWorkers = lastWorker ? (byte)0x18 : (byte)0;
            _runtimeState.SetWramByte(data.Constant("found-address"), previousWorkers); native[0xcfd1] = previousWorkers;
            var sounds = _sound.AttachPlayRequestAudit(); int nativeSoundStart = native.Sounds.Count;
            byte[] sentinel = [0xa5, 0x5a, 0x3c, 0xc3], expected = new byte[4];
            void Seed() { for (int i = 0; i < 4; i++) { _runtimeState.SetWramByte(0xcec0 + i, sentinel[i]); native[0xcec0 + i] = sentinel[i]; } }
            int update = 0, movements = 0;
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                bool moving = native[at] != 0;
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterInteractions: () =>
                { for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i]; }); update++;
                if (moving) movements++;
                FailIf(host.Npc.Active != (native[at] != 0) ||
                    Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != expected[i]) ||
                    native[at] != 0 && (host.Npc.Position != new Vector2(native[at + 13], native[at + 11]) ||
                        SomariaPrivate<int>(host, "_z") != unchecked((short)native.Word(at + 14)) ||
                        SomariaPrivate<int>(host, "_speedZ") != unchecked((short)native.Word(at + 0x14))) ||
                    _runtimeState.ReadWramByte(data.Constant("found-address")) != native[0xcfd1] ||
                    !sounds.Requests.SequenceEqual(native.Sounds.Skip(nativeSoundStart)),
                    $"Carpenter departure visit{update}: active={host.Npc.Active}/{native[at]:x2}, XY={host.Npc.Position}/{native[at + 13]},{native[at + 11]}, Z={SomariaPrivate<int>(host, "_z")}/{(short)native.Word(at + 14)}, speedZ={SomariaPrivate<int>(host, "_speedZ")}/{(short)native.Word(at + 0x14)}, found={_runtimeState.ReadWramByte(data.Constant("found-address")):x2}/{native[0xcfd1]:x2}, scratch={string.Join(',', Enumerable.Range(0,4).Select(i=>_runtimeState.ReadWramByte(0xcec0+i).ToString("x2")))}/{Convert.ToHexString(expected)}, sound={string.Join(',',sounds.Requests)}/{string.Join(',',native.Sounds.Skip(nativeSoundStart))}.");
                Seed();
            });
            Seed(); Step(4);
            _dialogue.ShowMessage("Departure remains enabled during text.", _player.Position.Y); native[0xcba0] = 1; Step(3);
            _dialogue.Close(); native[0xcba0] = 0; Step(9);
            if (lastWorker)
            {
                FailIf(movements != 16 || !host.Npc.Active || native[at] == 0 || !owner.MenusDisabled || !owner.BlocksGameplay ||
                    native[0xcc47] != 0x80 || native[0xcc48] != 0x25 || native[0xcc49] != 0 || native[0xcc4a] != 0x48 || native[0xcc4b] != 3 ||
                    !_transitions.IsTransitioning || _runtimeState.ReadWramByte(data.Constant("found-address")) != data.Constant("found-mask"),
                    "The last worker must remain allocated with input/menu held and request the genuine bridge-return warp on the boundary visit.");
                continue;
            }
            FailIf(movements != 16 || host.Npc.Active || owner.HasState || owner.BlocksGameplay ||
                _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != 0 || native[0xcc8a] != 0,
                "Carpenter must take16 native state2 steps from X=$08 through wrapped$ff..$f8, release control and stop moving after deletion.");
            // retain Link's mask for this separate post-retirement boundary,
            // so unrelated newly-enabled Link helpers cannot replace scratch.
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1); native[0xcc8a] = 1;
            Step(2);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0); native[0xcc8a] = 0;
        }
    }
}
