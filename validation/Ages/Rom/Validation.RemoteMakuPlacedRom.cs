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
            foreach (int scroll in new[] { 8, 8, 1, 1, 1 })
            {
                native.SetNativeByte(0xcd00, (byte)scroll);
                _runtimeState.SetField("wScrollMode", (byte)scroll);
                native.AdvanceInteractions(_entities.FrameCounter);
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                bool live = native[at] != 0;
                FailIf((_entities.InteractionSlots.Resolve(slot) is not null) != live,
                    $"Remote Maku {group:x}:{room:x2}, scroll {scroll}, obtained {obtained}, advised {advised}: allocation differs.");
                FailIf(_runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                    _runtimeState.ReadField("wMenuDisabled") != native[0xcc02],
                    $"Remote Maku {group:x}:{room:x2}, scroll {scroll}: native input mask differs.");
                if (!live) continue;
                foreach (int field in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 0x30, 0x32, 0x33, 0x3d, 0x3e, 0x3f })
                    FailIf(_runtimeState.ReadWramByte(at+field) != native[at+field],
                        $"Remote Maku {group:x}:{room:x2}, scroll {scroll}, byte {field:x2}: clone {_runtimeState.ReadWramByte(at+field):x2}, ROM {native[at+field]:x2}.");
            }
        }
        GD.Print("Validated all seven placed Ages remote Maku variants against native scroll admission, rejection and interpreter startup.");
    }
}
