namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateAgesRemoteMakuPlacedAdmissionRom()
    {
        foreach (var (group, room, essence, harp) in new[]
        {
            (0, 0x8d, 0, false), (0, 0x3a, 0, true), (1, 0x83, 1, false),
            (0, 0x03, 3, false), (0, 0x0a, 4, false), (3, 0x0f, 5, false),
            (1, 0x5c, 7, false)
        })
        foreach (var (obtained, advised) in new[] { (false, false), (true, true), (true, false) })
        {
            ReinitializeGameplayForValidation();
            if (obtained)
                _inventory.GiveTreasure(harp ? TreasureId.Harp : TreasureId.Essence, harp ? 1 : essence);
            _saveData.SetRoomFlag(group, room, 0x40, advised);
            LoadValidationRoom(group, room);
            var controller = _entities.EntityAdapters<RemoteMakuPlacedInteraction>().Single();
            FailIf(!controller.NativeInitializationPending, "Room parsing must allocate the pending controller.");
            foreach (var other in _entities.EntityAdapters<IRoomEntity>()
                .Where(entity => !ReferenceEquals(entity, controller)).ToArray())
                _entities.RetireEntity(other);
            int slot = _entities.InteractionSlots.RequireIndex(controller), at = 0xd040 + slot * 256;
            var native = new BraceletRom(_currentRoom, _player.Position, 0, _inventory.ActiveRing);
            native.LoadSave(_saveData);
            native.SetNativeByte(0xcc2d, (byte)group);
            native.SetNativeByte(0xcc30, (byte)room);
            // Isolate the same imported allocation for the original bank-zero dispatcher.
            native[at] = 1;
            native[at + 1] = (byte)controller.Npc.Record.Id;
            native[at + 2] = (byte)controller.Npc.Record.SubId;
            native[at + 3] = (byte)controller.Npc.Record.Var03;
            native[at + 0x0b] = (byte)controller.Npc.Position.Y;
            native[at + 0x0d] = (byte)controller.Npc.Position.X;
            // The original palette wait keeps the address of opcode $d1
            // until its thread completes. Visit that actual continuation
            // rather than merely the startup wait.
            bool paletteWaitSeen = false;
            bool verifyTail = group == 0 && room == 0x8d && obtained && !advised;
            var tailDatabase = verifyTail ? new RemoteMakuFirstEssenceDatabase() : null;
            var tailCursors = new HashSet<int>();
            foreach (int scroll in new[] { 8, 8, 1, 1, 1 }.Concat(
                obtained && !advised ? Enumerable.Repeat(1, verifyTail ? 750 : 110) : Enumerable.Empty<int>()))
            {
                native.SetNativeByte(0xcd00, (byte)scroll);
                _runtimeState.SetField("wScrollMode", (byte)scroll);
                native.AdvancePaletteThread();
                native.AdvanceInteractions(_entities.FrameCounter);
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                bool live = native[at] != 0;
                FailIf((_entities.InteractionSlots.Resolve(slot) is not null) != live,
                    $"Remote Maku {group:x}:{room:x2}, scroll {scroll}, obtained {obtained}, advised {advised}: allocation differs.");
                FailIf(_runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                    _runtimeState.ReadField("wMenuDisabled") != native[0xcc02],
                    $"Remote Maku {group:x}:{room:x2}, scroll {scroll}: native input mask differs.");
                if (!live) continue;
                var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot].fields;
                if (native[at + 4] == 1)
                {
                    FailIf(fields["var3d"] is not int era || era != native[at + 0x3d],
                        "Remote Maku actual physical map text index differs.");
                    FailIf(fields["var3f"] is not int text || text != native[at + 0x3f],
                        "Remote Maku actual physical source text selector differs.");
                    if (native[0xc4ab] != 0 && controller.NativeWaitCursor is int gate)
                    {
                        FailIf(gate != native.Word(at + 0x18), "Remote Maku actual palette continuation differs.");
                        paletteWaitSeen = true;
                    }
                    if (native[at + 6] != 0 || controller.NativeWaitCursor is not null)
                        FailIf(!fields.TryGetValue("related_obj2", out var cursor) || Convert.ToInt32(cursor) != native.Word(at + 0x18),
                            $"Remote Maku native wait opcode/continuation differs: {cursor}/{native.Word(at+0x18):x4}.");
                    if (native[at + 6] == 0 && native[at + 4] == 1 && scroll == 1 && !paletteWaitSeen)
                        FailIf(controller.NativeWaitCursor is null,
                            "Remote Maku source setmusic yield must retain the first unentered wait opcode.");
                    if (verifyTail && tailDatabase is not null)
                    {
                        int nativeCursor = native.Word(at + 0x18);
                        if (nativeCursor == tailDatabase.WaitCursor(6) + 1 || nativeCursor == tailDatabase.WaitCursor(14) + 1 ||
                            nativeCursor == tailDatabase.WaitCursor(16) || nativeCursor == tailDatabase.WaitCursor(17))
                        {
                            FailIf(controller.NativeWaitCursor != nativeCursor ||
                                !fields.TryGetValue("related_obj2", out var tailCursor) || Convert.ToInt32(tailCursor) != nativeCursor,
                                "Remote Maku must publish the actual successor of checkpalettefadedone/resetmusic/orroomflag after the native yield.");
                            tailCursors.Add(nativeCursor);
                        }
                    }
                }
                foreach (int field in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 0x30, 0x32, 0x33, 0x3d, 0x3e, 0x3f })
                    FailIf(_runtimeState.ReadWramByte(at+field) != native[at+field],
                        $"Remote Maku {group:x}:{room:x2}, scroll {scroll}, byte {field:x2}: clone {_runtimeState.ReadWramByte(at+field):x2}, ROM {native[at+field]:x2}.");
                // Declare text-thread completion in both fixtures, never
                // advance the interpreter early on either side.
                if (verifyTail && _dialogue.IsOpen && native[0xcba0] != 0)
                {
                    _dialogue.Close();
                    native[0xcba0] = 0;
                }
            }
            if (verifyTail)
                FailIf(tailCursors.Count != 4, "Remote Maku original two palette-completion, resetmusic and orroomflag yields must all be exercised.");
            if (obtained && !advised)
                FailIf(!paletteWaitSeen, "Remote Maku original palette-wait continuation was not exercised.");
        }
        GD.Print("Validated all seven placed Ages remote Maku variants against native scroll admission, rejection and interpreter startup.");
        ValidateRemoteMakuConfettiPhysicalFields();
    }

    [Godot.IgnoreMember]
    private void ValidateRemoteMakuConfettiPhysicalFields()
    {
        foreach (bool past in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(5, 0xf5);
            foreach (var actor in _entities.EntityAdapters<IRoomEntity>().ToArray()) _entities.RetireEntity(actor);
            _runtimeState.SetField("wScrollMode", 1);
            _runtimeState.SetField("wDisabledObjects", 0);
            var database = past ? (RemoteMakuEventDatabase)new RemoteMakuSecondEssenceDatabase() : new RemoteMakuFirstEssenceDatabase();
            var origin = new Vector2(16, 24);
            var effect = new RemoteMakuConfettiEffect();
            _hud.GetParent().AddChild(effect);
            effect.Initialize(database, _sound, origin, _entities);
            var spawner = _entities.EntityAdapters<RemoteMakuConfettiEffect.ConfettiSlot>().Single();
            int at = 0xd040 + _entities.InteractionSlots.RequireIndex(spawner) * 256;
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 0x78, 0x58);
            native[0xcd00] = 1; native[0xcc8a] = 0;
            native[0xffaa] = (byte)origin.Y; native[0xffac] = (byte)origin.X;
            native[at] = 1; native[at + 1] = 0x62; native[at + 2] = past ? (byte)1 : (byte)0;
            bool seenSpawner = false, seenPiece = false;
            for (int visit = 0; visit < 220; visit++)
            {
                _entities.UpdateNativeInteractionPass(_player, visit, lcdDisabled: true);
                native.AdvanceInteractions(visit);
                var slots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
                foreach (var piece in _entities.EntityAdapters<RemoteMakuConfettiEffect.ConfettiSlot>())
                {
                    int slot = _entities.InteractionSlots.RequireIndex(piece), addr = 0xd040 + slot * 256;
                    var fields = slots[slot].fields;
                    FailIf(native[addr] == 0 || native[addr + 1] != 0x62 || native[addr + 2] != (past ? 1 : 0) || piece.State != native[addr + 4],
                        $"Remote confetti {past} visit {visit}: slot/state differs.");
                    if (piece.State == 1) { seenSpawner = true; Check("var37", native[addr + 0x37]); }
                    if (piece.State == 2)
                    {
                        seenPiece = true;
                        Check("speed_tmp", native[addr + 0x11]); Check("var12", native[addr + 0x12]); Check("var13", native[addr + 0x13]);
                        if (past) Check("speed_z", unchecked((short)native.Word(addr + 0x14)));
                        else { Check("var3d", native[addr + 0x3d]); Check("var3e", native[addr + 0x3e]); }
                    }
                    void Check(string name, int expected) => FailIf(fields[name] is not (int or ushort or short or byte or sbyte) || Convert.ToInt32(fields[name]) != expected,
                        $"Remote confetti {past} visit {visit} slot {slot}: {name} differs from original.");
                }
            }
            FailIf(!seenSpawner || !seenPiece, "Remote confetti must observe both actual source states.");
            effect.Cancel(); effect.QueueFree();
        }
    }
}
