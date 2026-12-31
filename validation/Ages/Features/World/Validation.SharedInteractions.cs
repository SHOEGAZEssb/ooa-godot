
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedDungeonScripts()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            void Step(int count = 1) => StepGameplayUpdates(count, Vector2.Zero, batched: batch);
            LoadValidationRoom(4, 0x05);
            _player.WarpTo(new(104, 72));
            FailIf(_collision.Collides(_player.Position), "Maku Path reward approach must start on source floor.");
            var script = _entities.Entities<SharedDungeonScriptRoomEntity>().Single();
            _runtimeState.SetWramByte(0xcfc1, 0xa5); _runtimeState.SetWramByte(0xcfc2, 0x5a);
            Step();
            var rupee = _entities.Entities<GroundTreasurePickup>().Single();
            FailIf(script.Finished || rupee.Record.TreasureObject != "TREASURE_OBJECT_RUPEES_0c" ||
                rupee.Position != new Vector2(136, 72) || _runtimeState.ReadWramByte(0xcfc1) != 0 ||
                _runtimeState.ReadWramByte(0xcfc2) != 0, "Maku Path $20:$02 must clear scratch and spawn the source 30-Rupee object in state0.");
            Step();
            FailIf(!script.Finished, "Maku Path reward script must end on the update after spawnitem.");
            int rupees = _inventory.Rupees;
            StepGameplayUpdates(24, Vector2.Right, batched: batch);
            FailIf(_inventory.Rupees != rupees + 30 || !_saveData.HasRoomFlag(4, 0x05, 0x20),
                $"Maku Path floor approach must collect 30 Rupees and persist flag $20; Link={_player.Position}.");
            _dialogue.Close(); Step(8);
            LoadValidationRoom(4, 0x05); Step(2);
            FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0 || _entities.Entities<SharedDungeonScriptRoomEntity>().Count != 0,
                "Collected Maku Path Rupees must not respawn on re-entry.");

            LoadValidationRoom(4, 0x09);
            var torchState = SomariaPrivate<LightableTorchState>(_entities.Entities<LightableTorchScannerRoomEntity>().Single(), "_state");
            IsolateHerosCave(e => e is SharedDungeonScriptRoomEntity or LightableTorchScannerRoomEntity or LightableTorchRoomEntity);
            _player.WarpTo(new(120, 72));
            Step(2);
            var torches = _entities.Entities<LightableTorchRoomEntity>().ToArray();
            FailIf(torches.Length != 0, "The clean-US 4:09 layout contains no tile $08 for its placed scanner.");
            FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0, "Maku Path key must wait for exactly one lit torch.");
            // this placed source branch has no torch in its clean-US layout.
            // Stage its external count; D3 below exercises the actual PART producer.
            torchState.IncrementLitCount();
            Step();
            FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0, "Torch equality must yield before spawning the key.");
            Step();
            var key = _entities.Entities<GroundTreasurePickup>().Single();
            FailIf(key.Record.TreasureObject != "TREASURE_OBJECT_SMALL_KEY_01" || key.Record.SpawnMode != TreasureSpawnMode.FromScreenTop ||
                key.Position != new Vector2(168, 24), "Maku Path $20:$03 must create its falling Small Key at $18,$a8.");
            Step(26); // stairs: initial wait30, then checknoenemies yields.
            FailIf(_saveData.HasRoomFlag(4, 0x09, 0x80), "Maku Path stairs set completion before wait30 and checknoenemies.");
            Step(3); // checknoenemies, sound, then flag write.
            FailIf(!_saveData.HasRoomFlag(4, 0x09, 0x80), "Maku Path stairs must publish flag $80 after its solve cue.");
            Step(2); // puff, then wait15 installs.
            Step(14);
            FailIf(_currentRoom.GetPackedStorageMetatile(0x1a) == 0x45, "Maku Path stairs appeared before the fifteenth wait update.");
            Step();
            FailIf(_currentRoom.GetPackedStorageMetatile(0x1a) != 0x45, "Maku Path stairs must replace tile $1a with $45 on wait expiry.");
            LoadValidationRoom(4, 0x09); Step(2);
            FailIf(_currentRoom.GetPackedStorageMetatile(0x1a) != 0x45, "Maku Path stairs must survive room re-entry.");

            LoadValidationRoom(4, 0x55);
            IsolateHerosCave(e => e is SharedDungeonScriptRoomEntity or LightableTorchScannerRoomEntity or LightableTorchRoomEntity);
            _player.WarpTo(new(120, 72)); Step(2);
            torches = _entities.Entities<LightableTorchRoomEntity>().ToArray();
            FailIf(torches.Length != 2, "D3 room 4:55 requires its two source torches.");
            torches[0].ApplySeedHit(torches[0].CollisionBounds, torches[0].Position, ItemId.EmberSeed, new List<RoomEntitySpawn>());
            Step(4);
            FailIf(_currentRoom.GetPackedStorageMetatile(0x4c) == 0xf1, "One lit torch must not satisfy D3's exact-two chest script.");
            torches[1].ApplySeedHit(torches[1].CollisionBounds, torches[1].Position, ItemId.EmberSeed, new List<RoomEntitySpawn>());
            Step(); Step(3); Step(14);
            FailIf(_currentRoom.GetPackedStorageMetatile(0x4c) == 0xf1, "D3 chest appeared before its separate sound, puff and wait15 commands.");
            Step();
            FailIf(_currentRoom.GetPackedStorageMetatile(0x4c) != 0xf1 || _entities.Entities<SharedDungeonScriptRoomEntity>().Count != 0,
                "D3's exact-two script must write chest $f1 and end on the fifteenth wait update.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateWingRewardScriptSlotsRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool full in new[] { false, true })
        foreach (var (room, subid, name) in new[]
        {
            (0x27, 1, "TREASURE_OBJECT_RUPEES_0c"),
            (0x28, 0, "TREASURE_OBJECT_FEATHER_00")
        })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(6, room);
            var script = _entities.Entities<SharedDungeonScriptRoomEntity>().Single();
            F1Retain(script);
            _player.WarpTo(new(24, 24));
            _player.BeginCutsceneControl();
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                0, (int)_player.Position.X, (int)_player.Position.Y);
            native[0xcc39] = 2;
            int slot = _entities.InteractionSlot(script);
            int parent = 0xd040 + slot * 256;
            native[parent] = 1; native[parent+1] = 0x20; native[parent+2] = (byte)subid;
            native[parent+11] = (byte)script.Position.Y; native[parent+13] = (byte)script.Position.X;
            native[0xcfc1] = 0xa5; native[0xcfc2] = 0x5a;
            _runtimeState.SetWramByte(0xcfc1, 0xa5); _runtimeState.SetWramByte(0xcfc2, 0x5a);
            if (full) FillClinkSlots(_entities, address => native[address], (address,value) => native[address] = value, 40);
            void Step() => StepGameplayUpdates(1, Vector2.Zero, batched: batched,
                afterUpdate: () => native.AdvanceInteractions());
            Step();
            var child = _entities.Entities<GroundTreasurePickup>().SingleOrDefault();
            var nativeChildren = Enumerable.Range(2, 14).Select(i => 0xd040+i*256)
                .Where(address => native[address] != 0 && native[address+1] == 0x60).ToArray();
            FailIf(script.Finished || native[parent+4] != 1 || _entities.InteractionSlot(script) != slot ||
                _runtimeState.ReadWramByte(0xcfc1) != native[0xcfc1] || _runtimeState.ReadWramByte(0xcfc2) != native[0xcfc2] ||
                (child is null) != full || nativeChildren.Length != (full ? 0 : 1),
                $"Wing reward $20:{subid:x2} full={full}: first visit must retain its parent, clear scratch, and allocate only if a separate child slot is available.");
            VerifyCapturedSharedDungeonScript(script, native, parent, slot);
            if (!full)
            {
                int childAddress = 0xd040+_entities.InteractionSlot(child!)*256;
                FailIf(childAddress != nativeChildren[0] || childAddress == parent ||
                    child!.Record.TreasureObject != name || (int)child.State != native[childAddress+4],
                    $"Wing reward $20:{subid:x2}: original treasure must initialize from a distinct physical slot on the same visit.");
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                    .Slots["interaction"][(childAddress - 0xd040) / 256];
                foreach (var (field,offset) in new (string,int)[] { ("id",1),("subid",2),("state",4),
                    ("var30",0x30),("var31",0x31),("var32",0x32) })
                    FailIf(!captured.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[childAddress+offset],
                        $"Wing reward $20:{subid:x2} actual source treasure {field} differs.");
                FailIf(child.Record.GrabMode != (subid == 1 ? TreasureGrabMode.NoChange : TreasureGrabMode.TwoHands),
                    "The actual native rupee row must not start a feather-like item hold.");
            }
            Step();
            FailIf(!script.Finished || native[parent] != 0 || _entities.InteractionSlots.Resolve(slot) is not null ||
                _entities.Entities<GroundTreasurePickup>().Count != (full ? 0 : 1),
                $"Wing reward $20:{subid:x2} full={full}: source scriptend must release the parent on the following visit with no retry or duplicate child.");
        }
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0x09);
            var script = _entities.Entities<SharedDungeonScriptRoomEntity>().Single(actor => actor.Record.SubId == 1);
            F1Retain(script);
            _player.WarpTo(new(120, 72));
            _player.BeginCutsceneControl();
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                0, (int)_player.Position.X, (int)_player.Position.Y);
            native[0xcc39] = 0x0d; // Maku Path source table.
            int slot = _entities.InteractionSlot(script);
            int parent = 0xd040 + slot * 256;
            native[parent] = 1; native[parent + 1] = 0x20; native[parent + 2] = 1;
            native[parent + 11] = (byte)script.Position.Y; native[parent + 13] = (byte)script.Position.X;
            // Keep the native script in its first 30-update wait, before the
            // enemy gate and tile mutation run in the full gameplay fixture.
            for (int tick = 0; tick < 30; tick++)
            {
                if (tick == 5)
                {
                    script.WriteCounter2Alias(3);
                    native[parent + 7] = 3;
                }
                StepGameplayUpdates(1, Vector2.Zero, batched: batched,
                    afterUpdate: () => native.AdvanceInteractions());
                FailIf(script.Finished || native[parent + 6] != 30 - tick,
                    $"Maku Path stair script native wait at visit {tick}: {native[parent + 6]}.");
                VerifyCapturedSharedDungeonScript(script, native, parent, slot);
            }
            for (int remaining = 2; remaining >= 0; remaining--)
            {
                StepGameplayUpdates(1, Vector2.Zero, batched: batched,
                    afterUpdate: () => native.AdvanceInteractions());
                FailIf(script.Finished || native[parent + 6] != 0 || native[parent + 7] != remaining,
                    $"Maku Path script alias must consume counter2 only after counter1: {remaining}.");
                VerifyCapturedSharedDungeonScript(script, native, parent, slot);
            }
        }
    }

    private void VerifyCapturedSharedDungeonScript(SharedDungeonScriptRoomEntity script, SomariaRom native, int parent, int slot)
    {
        var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
        FailIf(captured.occupied != true, "Live shared dungeon script was not captured in its physical allocation.");
        foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4) })
            FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[parent + offset],
                $"Shared dungeon script {field}: {value}/{native[parent + offset]}.");
        FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != native.Word(parent + 0x0c) ||
            Convert.ToInt32(captured.fields["y_fixed"]) != native.Word(parent + 0x0a),
            "Shared dungeon script source coordinates differ.");
        foreach (var (field, offset) in new (string, int)[] { ("counter1", 6), ("counter2", 7) })
            FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[parent + offset],
                $"Shared dungeon interpreter {field}: {value}/{native[parent + offset]}.");
    }

    [Godot.IgnoreMember]
    private void ValidateSwitchTriggerTranslatorRom()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0x53);
            IsolateHerosCave(e => e is SwitchTriggerTranslatorRoomEntity);
            var translator = _entities.Entities<SwitchTriggerTranslatorRoomEntity>().Single();
            var rom = new BraceletRom(_currentRoom, _player.Position, 2, _inventory.ActiveRing);
            rom.LoadSave(_saveData);
            rom[0xcd00] = 1;
            rom.ParseObjectAddress(0x698f); // actual group4Map53ObjectData
            int index = _entities.InteractionSlots.RequireIndex(translator);
            int address = 0xd040 + index * 256;
            FailIf(rom[address+1] != 0x24 || rom[address+2] != 0x21,
                "The source translator must occupy the actual first placed slot.");
            for (int slot = 2; slot < 16; slot++)
                if (slot != index) rom[0xd040+slot*256] = 0;
            var priorText = _entities.TextActiveSource;
            try
            {
                foreach (bool text in new[] { false, true })
                foreach (byte value in new byte[] { 0, 4, 0x80, 0x84, 0 })
                {
                    _entities.TextActiveSource = () => text;
                    _runtimeState.SetWramByte(0xcdd3, value); rom[0xcdd3] = value;
                    _entities.SetTrigger(1, true); _entities.SetTrigger(7, true); rom[0xcca0] = 0x82;
                    rom[0xcba0] = text ? (byte)1 : (byte)0;
                    StepGameplayUpdates(1, Vector2.Zero, batched: batch);
                    rom.AdvanceInteractions(_entities.FrameCounter);
                    var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][index].fields;
                    foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                        FailIf(!fields.TryGetValue(field, out var actual) || Convert.ToInt32(actual) != rom[address+offset],
                            $"Trigger translator native {field} differs.");
                    FailIf(_entities.ActiveTriggers != rom[0xcca0], "Trigger translator actual source switch bit differs.");
                }
            }
            finally { _entities.TextActiveSource = priorText; }
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateSharedSwitchesAndSarcophagi()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            void Step(int count = 1) => StepGameplayUpdates(count, Vector2.Zero, batched: batch);
            LoadValidationRoom(4, 0x53);
            IsolateHerosCave(e => e is SwitchTriggerTranslatorRoomEntity);
            var translator = _entities.Entities<SwitchTriggerTranslatorRoomEntity>().Single();
            FailIf(translator.Visible, "The trigger translator is a logic-only native interaction.");
            _entities.SetTrigger(1, true); _entities.SetTrigger(7, true);
            _runtimeState.SetWramByte(0xcdd3, 4);
            var incomingPresentation = translator.PrepareForScreenTransition([]);
            FailIf(incomingPresentation != ScreenTransitionPresentation.Hidden || translator.Visible ||
                translator.Finished || _entities.ActiveTriggers != 0x86,
                "The trigger translator must remain hidden while publishing its native trigger during incoming preload.");
            var text = _entities.TextActiveSource;
            try
            {
                _entities.TextActiveSource = () => true;
                foreach (byte switches in new byte[] { 0, 4, 0x80, 0x84, 0 })
                {
                    _runtimeState.SetWramByte(0xcdd3, switches); Step(3);
                    FailIf(_entities.ActiveTriggers != (0x82 | (switches & 4)), "INTERAC $24:$21 must mirror only switch bit 2 even under text.");
                }
            }
            finally { _entities.TextActiveSource = text; }
            foreach (int mask in new[] { 0, 1, 2, 4, 8, 15, 0 })
            {
                int[] rooms = [0x5d, 0x5f, 0x61, 0x63];
                for (int i = 0; i < 4; i++) _saveData.SetRoomFlag(4, rooms[i], 0x40, (mask & (1 << i)) != 0);
                _runtimeState.SetWramByte(0xcdd3, 0x05);
                LoadValidationRoom(4, 0x66);
                var restore = _entities.Entities<DungeonCrystalRestoreRoomEntity>().Single();
                // exercise the actual incoming preload entry separately from ordinary dispatch.
                if (mask == 15)
                {
                    var presentation = restore.PrepareForScreenTransition([]);
                    FailIf(presentation != ScreenTransitionPresentation.Hidden || restore.Visible || !restore.Finished,
                        "The native crystal restore interaction must delete without exposing a visible root during scrolling.");
                }
                Step();
                FailIf(_runtimeState.ReadWramByte(0xcdd3) != (0x05 | mask << 4) || _entities.Entities<DungeonCrystalRestoreRoomEntity>().Count != 0,
                    $"INTERAC $21:$18 must OR the four crystal flags into bits 4..7 and delete, mask=${mask:x2}.");
            }
            foreach (var c in new (int Group, int Room, int Count)[] { (1,0x5b,1), (1,0x6d,1), (1,0x7c,1), (5,0xc7,6) })
            {
                LoadValidationRoom(c.Group, c.Room); Step();
                var actors = _entities.Entities<SarcophagusRoomEntity>();
                FailIf(actors.Count != c.Count || actors.Any(e => e.State != 1), $"Room {c.Group:x1}:{c.Room:x2} must initialize all {c.Count} source sarcophagi.");
                _saveData.SetRoomFlag(c.Group, c.Room, 0x40); LoadValidationRoom(c.Group, c.Room); Step();
                int remaining = c.Group == 5 ? 5 : 0;
                FailIf(_entities.Entities<SarcophagusRoomEntity>().Count != remaining, $"Room {c.Group:x1}:{c.Room:x2} must suppress only nonzero-subid sarcophagi after flag $40.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDecorationsAndGasha()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            void Step(int count = 1) => StepGameplayUpdates(count, Vector2.Zero, batched: batch);
            _saveData.SetMakuTreeState(4); _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved);
            foreach (bool finished in new[] { false, true, false })
            foreach (var c in new (int Group, int Room, int X, int Y)[] { (0,0x38,0x84,0x40), (0,0x67,0x50,0x3c), (1,0x67,0x50,0x3c) })
            {
                _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, finished);
                LoadValidationRoom(c.Group, c.Room);
                FailIf(_entities.EntityAdapters<MakuLinkStatueRoomEntity>().Count() != 1,
                    $"Room {c.Group:x1}:{c.Room:x2} must allocate its $6b:$15 slot before the finished-game gate.");
                Step();
                var statues = _entities.EntityAdapters<MakuLinkStatueRoomEntity>().ToArray();
                FailIf(statues.Length != (finished ? 1 : 0), $"Room {c.Group:x1}:{c.Room:x2} statue finished-game gate differs.");
                if (finished) FailIf(statues[0].Node.Position != new Vector2(c.X, c.Y) ||
                    _currentRoom.GetTerrainInfo(new(c.X, c.Y)).Collision != 0x0f,
                    $"Room {c.Group:x1}:{c.Room:x2} statue lost its source position/solid tile.");
            }
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
            foreach (bool portal in new[] { false, true, false })
            {
                LoadValidationRoom(0, 0x38);
                FailIf(_entities.Entities<MakuPortalDecorationRoomEntity>().Count != 1, "Maku Tree must allocate its $dc:$14 helper after $87:$00.");
                // stage only this native handler's external tile input.
                _currentRoom.SetPositionTileAndCollision(new(0x78,0x58), portal ? (byte)0xdc : (byte)0xf9, null, 0);
                Step(3);
                FailIf(_entities.Entities<MakuPortalDecorationRoomEntity>().Count != 0 ||
                    _entities.Entities<DecorationRoomEntity>().Count != (portal ? 1 : 0), "Maku Tree portal helper must create $80:$00 only for tile $dc, then delete.");
                if (portal) FailIf(_entities.Entities<DecorationRoomEntity>().Single().Position != new Vector2(0x78,0x58), "Portal decoration must copy its producer's XY bytes.");
            }
            _saveData.SetGlobalFlag(AgesGlobalFlag.MoblinsKeepDestroyed, false);
            LoadValidationRoom(0, 0x09); Step();
            var flag = _entities.Entities<DecorationRoomEntity>().Single();
            FailIf(flag.Position != new Vector2(0x5e,0x18) || !flag.Visible, "King Moblin's flag must initialize at its source placement.");
            _saveData.SetGlobalFlag(AgesGlobalFlag.MoblinsKeepDestroyed); Step();
            FailIf(flag.Finished, "The $80:$01 destruction gate runs only in state0.");
            LoadValidationRoom(0, 0x09); Step();
            FailIf(_entities.Entities<DecorationRoomEntity>().Count != 0, "Destroyed King Moblin Keep must hide the flag on re-entry.");

            foreach (var c in new (int Room, int Essence, int X, int Y)[] { (0xe0,3,0x38,0x58), (0xe1,6,0x48,0x38), (0xe2,5,0x48,0x38) })
            {
                ReinitializeGameplayForValidation();
                LoadValidationRoom(0, c.Room);
                var producer = _entities.Entities<MakuGashaRewardRoomEntity>().Single();
                FailIf(_entities.InteractionSlot(producer) != 2, "Maku Gasha room-load helper must allocate slot $d2 before initializeRoom/placed objects.");
                Step();
                FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0 || !producer.Finished, "Missing essence must delete the Gasha helper without a reward.");
                _inventory.GiveTreasure(TreasureId.Essence, (c.Essence + 1) & 7);
                LoadValidationRoom(0, c.Room); Step();
                FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0, $"Maku room 0:{c.Room:x2} accepted the wrong essence.");
                _inventory.GiveTreasure(TreasureId.Essence, c.Essence);
                LoadValidationRoom(0, c.Room);
                Vector2 rewardPoint = new(c.X,c.Y);
                var approach = new[] { Vector2.Right, Vector2.Down, Vector2.Left, Vector2.Up }.First(direction =>
                    new[] { 8,16,24 }.All(distance => !_collision.Collides(rewardPoint + direction * distance)));
                _player.WarpTo(rewardPoint + approach * 24); Step(2);
                var reward = _entities.Entities<GroundTreasurePickup>().Single();
                FailIf(reward.Position != new Vector2(c.X,c.Y) || reward.Record.TreasureObject != "TREASURE_OBJECT_GASHA_SEED_07",
                    $"Maku room 0:{c.Room:x2} lost its Gasha Seed $34:$07 position or identity.");
                FailIf(_collision.Collides(_player.Position), "Gasha approach must begin on the source floor.");
                int seeds = _inventory.GashaSeeds;
                StepGameplayUpdates(24, -approach, batched: batch); Step(40);
                FailIf(_inventory.GashaSeeds != seeds + 1 || !_saveData.HasRoomFlag(0,c.Room,0x20),
                    $"Maku room 0:{c.Room:x2} Gasha pickup must grant one seed and set item flag $20.");
                _dialogue.Close(); Step(4);
                LoadValidationRoom(0,c.Room); Step(2);
                FailIf(_entities.Entities<GroundTreasurePickup>().Count != 0, "Collected Maku Gasha reward must not respawn.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedEntryText()
    {
        foreach (bool batch in new[] { false, true })
        foreach (var c in new (int SourceGroup, int SourceRoom, int Group, int Room, int Text)[] {
            (4,0xea,4,0xd0,0x0209), (1,0xba,5,0xf9,0x120a) })
        {
            ReinitializeGameplayForValidation();
            void Step(int count = 1, Vector2? move = null) => StepGameplayUpdates(count, move ?? Vector2.Zero, batched: batch);
            LoadValidationRoom(c.Group, c.Room); _player.WarpTo(new(120,136)); Step();
            FailIf(_entities.Entities<RoomEntryTextRoomEntity>().Count != 0 || _dialogue.IsOpen,
                "Direct loading without wScrollMode bit $02 must delete entry text.");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                LoadValidationRoom(c.SourceGroup,c.SourceRoom);
                _transitions.ApplyWarp(_player, new(c.SourceGroup,c.SourceRoom,-1,0,4,c.Group,c.Room,0xff,9,3,SourceFallback:true));
                int updates = 0;
                while (IsTransitioning && updates++ < 160) Step();
                FailIf(IsTransitioning, "Entry text warp did not finish its native entrance walk.");
                FailIf(_collision.Collides(_player.Position), "Entry text must approach its actor through the original entrance floor.");
                for (int i = 0; i < 16 && !_dialogue.IsOpen; i++) Step(move: Vector2.Up);
                FailIf(!_dialogue.IsOpen || _dialogue.SourceTextId != c.Text,
                    $"Room {c.Group:x1}:{c.Room:x2} warp entry must show TX_{c.Text:x4}; active={_rooms.ActiveGroup:x1}:{_currentRoom.Id:x2}, Link={_player.Position}, helpers={_entities.Entities<RoomEntryTextRoomEntity>().Count}, text={_dialogue.SourceTextId}.");
                _dialogue.Close(); Step(4);
                FailIf(_entities.Entities<RoomEntryTextRoomEntity>().Count != 0 || _dialogue.IsOpen,
                    "Entry text must delete after opening its message and remain closed until re-entry.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryCompanionBarrierAllocationRom()
    {
        foreach (var (room, root, next) in new[] { (0x22, 0x5a69, 0x24), (0x24, 0x5a72, 0x22) })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(AgesGlobalFlag.TuniNutPlaced, false);
            LoadValidationRoom(0, room);
            var barrier = _entities.EntityAdapters<SymmetryCompanionBarrierRoomEntity>().Single();
            int slot = _entities.InteractionSlots.RequireIndex(barrier), at = 0xd040 + slot * 256;
            var native = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff, game: OracleGame.Ages);
            native.LoadSave(_saveData);
            native[0xcc05] = 2; native[0xcd00] = 0;
            native.GeneratePlacementBuffer();
            native.ParseObjectAddress(root);
            void Compare()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
                foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                        $"Original Symmetry restriction room {room:x2}, slot {slot}, {field} differs.");
            }
            Compare();
            var destination = _gameplaySession!.Rooms.GetRoom(0, next);
            _entities.BeginScreenTransition(0, destination, Vector2.Right * destination.Width, _player);
            SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(0x49d7, bank: 1); // setObjectsEnabledTo2
            FailIf(native[at] != 2 || !_entities.IsOutgoingEntity(barrier),
                "Original source and clone must retain the outgoing physical barrier slot.");
            Compare();
            _entities.FinishScreenTransition();
            FailIf(_entities.InteractionSlots.Resolve(slot) == barrier, "Outgoing restriction must retire at scroll completion.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryCompanionBarrier()
    {
        foreach (bool batch in new[] { false, true })
        foreach (int id in new[] { 0x0b, 0x0c, 0x0d })
        foreach (var c in new (int Room, int X)[] { (0x22,0x38), (0x24,0x68) })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(AgesGlobalFlag.TuniNutPlaced, false);
            _saveData.WriteWramByte(AgesWramAddress.wAnimalCompanion,(byte)id);
            Vector2 start = new(c.X,32);
            CompanionRuntimeState.BeginAnimalRide(_runtimeState,_saveData,id,start,ObjectDirection.Up);
            LoadValidationRoom(0,c.Room);
            IsolateHerosCave(e => e is ICompanionBarrierTarget or SymmetryCompanionBarrierRoomEntity);
            var barrier = _entities.EntityAdapters<SymmetryCompanionBarrierRoomEntity>().Single();
            int barrierSlot = _entities.InteractionSlots.RequireIndex(barrier);
            int address = 0xd040 + barrierSlot * 256;
            FailIf(barrier.PresentationNode is not null || _runtimeState.ReadWramByte(address) != 1 ||
                _runtimeState.ReadWramByte(address + 1) != 0x71 || _runtimeState.ReadWramByte(address + 2) != 0x0d,
                "Symmetry restriction must own the source graphics-free INTERAC $71:$0d slot.");
            FailIf(_collision.Collides(start), "Symmetry barrier approach must start on source floor.");
            void Step(int count = 1, Vector2? move = null) => StepGameplayUpdates(count, move ?? Vector2.Zero, batched: batch);
            Step(2);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                for (int i = 0; i < 40 && !_dialogue.IsOpen; i++) Step(move: Vector2.Up);
                int expected = id switch { 0x0b => 0x200a, 0x0c => 0x2109, _ => 0x220a };
                var companion = _entities.EntityAdapters<IRoomEntity>().OfType<ICompanionBarrierTarget>().Single();
                FailIf(!_dialogue.IsOpen || _dialogue.SourceTextId != expected || (int)companion.BarrierPosition.Y != 17,
                    $"Room 0:{c.Room:x2}, companion ${id:x2}: native boundary must clamp Y=$11 and show TX_{expected:x4}; position={companion.BarrierPosition}.");
                _dialogue.Close(); Step(5, Vector2.Down);
            }
            _saveData.SetGlobalFlag(AgesGlobalFlag.TuniNutPlaced); Step();
            FailIf(_entities.EntityAdapters<SymmetryCompanionBarrierRoomEntity>().Any(), "Restored Tuni Nut must delete the Symmetry restriction.");
        }
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.WriteWramByte(AgesWramAddress.wDimitriState, 0x80);
            _saveData.WriteWramByte(AgesWramAddress.wAnimalCompanion, 0x0c);
            _inventory.GiveTreasure(TreasureId.Bracelet, 1); _inventory.EquipB(TreasureId.Bracelet);
            LoadValidationRoom(0, 0x22);
            IsolateHerosCave(e => e is SymmetryCompanionBarrierRoomEntity);
            _entities.Spawn(new DimitriCompanionSpawn(new(56, 40), ObjectDirection.Down, 0, 0x22));
            _player.WarpTo(new(56, 64)); _player.Face(Vector2I.Up);
            FailIf(_collision.Collides(_player.Position), "Carried-Dimitri barrier approach must begin on source floor.");
            StepGameplayUpdates(8, Vector2.Up, ["move_up"], batched: batch);
            var dimitri=_entities.Entities<DimitriCompanionRoomEntity>().Single();
            StepGameplayUpdates(1, Vector2.Zero, ["item"], ["item"], batch);
            StepGameplayUpdates(16, Vector2.Zero, ["item"], batched: batch);
            FailIf(!_player.IsCarryingObject || dimitri.Phase != DimitriPhase.Carried,
                $"Symmetry approach must lift Dimitri through the actual Bracelet parent; Link={_player.Position}, phase={dimitri.Phase}.");
            for (int i = 0; i < 60 && !_dialogue.IsOpen; i++)
                StepGameplayUpdates(1, Vector2.Up, ["item", "move_up"], batched: batch);
            FailIf(!_dialogue.IsOpen || _dialogue.SourceTextId != 0x2109 || _player.IsCarryingObject || dimitri.Phase != DimitriPhase.ThrownLanding,
                $"Symmetry barrier must drop carried Dimitri through state2/substate3 and show TX_2109; phase={dimitri.Phase}, Link={_player.Position}, Dimitri={dimitri.PrecisePosition}.");
            _dialogue.Close(); StepGameplayUpdates(60, Vector2.Zero, batched: batch);
            FailIf(_player.IsCarryingObject || _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != 0,
                "Carried-Dimitri barrier completion must release the Bracelet pose and input.");
        }
    }
}
