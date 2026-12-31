namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateDarkRoomRewardProducerRom()
    {
        foreach (var (lit, collected, full) in new[]
        {
            (0, false, false), (1, false, false), (2, false, false),
            (3, false, false), (2, true, false), (2, false, true)
        })
        {
            ReinitializeGameplayForValidation();
            const int group = 5, room = 0xed;
            _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlagItem, collected);
            LoadValidationRoom(group, room);
            var producer = _entities.Entities<DarkRoomRewardRoomEntity>().Single();
            var state = _entities.Entities<DarkRoomHandlerRoomEntity>().Single().State;
            int parent = _entities.InteractionSlots.RequireIndex(producer), at = 0xd040 + parent * 256;
            for (int i = 0; i < lit; i++) state.IncrementLitCount();
            var native = new BraceletRom(_currentRoom, _player.Position, 0, _inventory.ActiveRing);
            native.LoadSave(_saveData);
            native.SetNativeByte(0xcc2d, group);
            native.SetNativeByte(0xcc30, room);
            native.SetNativeByte(0xcc8f, (byte)lit);
            native.SetNativeByte(0xcd00, 1);
            native.SetResidentObjectGraphics(0, 0x7a);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(group, room));
            FailIf(native[at+1] != 0xdc || native[at+2] != 0,
                "The Graveyard Key producer must allocate the same original physical slot.");
            void CompareProducer()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][parent];
                foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[at+offset],
                        $"Graveyard reward physical {field} differs (lit {lit}, collected {collected}).");
            }
            CompareProducer();
            if (full)
            {
                native.SetNativeByte(0xcc8a, 2);
                _runtimeState.SetField("wDisabledObjects", 2);
                while (_entities.InteractionSlotAvailable)
                {
                    var effect = new StationaryDebrisEffect();
                    effect.Initialize(AgesGameContent.AssetRoot, new(24, 24), 0);
                    var filler = new InteractionSlotValidationEntity(effect, static _ => {});
                    _entities.AddEntity(filler);
                    int address = 0xd040 + _entities.InteractionSlots.RequireIndex(filler) * 256;
                    native[address] = 1; native[address + 1] = 0x48; native[address + 4] = 1;
                }
            }
            for (int visit = 0; visit < 2; visit++)
            {
                native.AdvanceInteractions(_entities.FrameCounter);
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                int childSlot = Enumerable.Range(2, 14).FirstOrDefault(index =>
                    native[0xd040 + index*256] != 0 && native[0xd041 + index*256] == 0x60, -1);
                var child = _entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                FailIf(producer.Finished != (native[at] == 0) || (child is not null) != (childSlot >= 0),
                    $"Graveyard reward visit {visit}, lit {lit}, collected {collected}, full {full}: allocation differs.");
                if (!producer.Finished) CompareProducer();
                if (child is null) continue;
                int address = 0xd040 + childSlot*256;
                FailIf(_entities.InteractionSlot(child) != childSlot || child.State != PickupState.Spawning ||
                    child.SpawnSubstate != native[address+5] || child.SpawnCounter != native[address+6],
                    $"Graveyard reward visit {visit}: child physical allocation, initialization or delay differs.");
            }
        }
        GD.Print("Validated native Graveyard Key state-zero predicate, child-before-parent-retirement, full pool and first delay visits.");
    }
}
