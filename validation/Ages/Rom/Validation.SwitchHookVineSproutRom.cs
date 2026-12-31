
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSwitchHookVineSproutRom()
    {
        foreach (int releaseHeight in new[] { 0, -4 })
        {
            ReinitializeGameplayForValidation();
            _saveData.WriteWramByte(VineSproutDatabase.PositionAddress, 0x41);
            LoadValidationRoom(1, 0x2c);
            _player.WarpTo(new(72, 72));
            StepGameplayUpdates(2, Vector2.Zero);
            var vine = _entities.Entities<VineSproutRoomEntity>().Single();
            var definition = new VineSproutDatabase().Record(vine.NativeSubId);
            var origin = vine.Position;
            int packed = _currentRoom.GetPackedPosition(origin);
            var target = origin + new Vector2(16, 0);
            byte saved = SomariaPrivate<byte>(vine, "_underlyingTile");
            var rom = new EnemyStatusRom(_currentRoom, _saveData, 0);
            const int address = 0xd080;
            var placement = new BraceletRom(_currentRoom, _player.Position, 2, 0xff);
            placement.LoadSave(_saveData);
            placement.ParseObjectStream([0xf7,0,0x62,(byte)vine.NativeSubId,0,0,0xff]);
            rom[address] = placement[0xd080]; rom[address + 1] = AgesEnemyId.VineSprout;
            rom[address + 2] = (byte)vine.NativeSubId;
            rom[address + 4] = 1; rom[address + 6] = (byte)vine.NativeCounter;
            rom.Word(address + 10, (int)(origin.Y * 256));
            rom.Word(address + 12, (int)(origin.X * 256));
            rom[address + 0x24] = 0xe2; rom[address + 0x25] = 0x10;
            rom[address + 0x26] = (byte)definition.CollisionRadiusY;
            rom[address + 0x27] = (byte)definition.CollisionRadiusX;
            rom[address + 0x29] = 1;
            rom[address + 0x31] = saved; rom[address + 0x32] = (byte)packed; rom[address + 0x33] = 1;
            int persisted = VineSproutDatabase.PositionAddress + vine.NativeSubId;
            rom[persisted] = (byte)vine.PersistedPosition;
            rom.HitWithSword(ItemCollisionType.SwitchHook, 0);
            vine.BeginSwitchHook(_player.Position);
            FailIf(rom[address + 4] != 3 || rom[address + 5] != 0 ||
                (rom[address + 0x24] & 0x80) != 0 || !vine.SwitchHookHeld,
                "Native Vine Sprout collision must select $03:$00 and disable contact.");
            int update = 0;
            void Tick()
            {
                vine.UpdateFrame(new(_player, update, false, null), []);
                rom.Update(update++, _player.Position);
                int page = _entities.EnemySlots.IndexOf(vine);
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][page];
                FailIf(!captured.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != rom[address],
                    $"Vine actual allocation retained through hook update {update} differs.");
                FailIf(vine.NativeState != rom[address + 4] || vine.NativeSubstate != rom[address + 5] ||
                    vine.NativeCounter != rom[address + 6] || (vine.NativeZFixed & 0xffff) != rom.Word(address + 14) ||
                    vine.Position != new Vector2(rom.Word(address + 12) / 256f, rom.Word(address + 10) / 256f) ||
                    vine.PersistedPosition != rom[persisted],
                    $"Native Vine Sprout hook state, position, Z or persistence differs at update {update}.");
                foreach (Vector2 point in new[] { origin, target })
                {
                    int tile = _currentRoom.GetPackedPosition(point);
                    FailIf(_currentRoom.GetMetatile(point) != rom[0xcf00 + tile] ||
                        _currentRoom.GetTerrainInfo(point).Collision != rom[0xce00 + tile],
                        "Vine Switch Hook tile occupancy must match original.");
                }
            }
            Tick(); Tick();
            FailIf(_currentRoom.GetMetatile(origin) != saved || vine.NativeSubstate != 1,
                "Hook latch must restore source tile on the first enemy visit.");
            vine.CopySwitchHookPosition(target + new Vector2(3.25f, -2.5f), releaseHeight);
            rom[address + 11] = (byte)(target.Y - 2.5f);
            rom[address + 13] = (byte)(target.X + 3.25f);
            rom[address + 15] = unchecked((byte)releaseHeight);
            vine.SwapSwitchHook(); rom[address + 5] = 2;
            Tick();
            vine.ReleaseSwitchHook(); rom[address + 5] = 3;
            int ticks = 0;
            do { Tick(); ticks++; } while (vine.NativeState == 3 && ticks < 20);
            FailIf(vine.NativeState != 1 || vine.Position != target || ticks != (releaseHeight == 0 ? 1 : 9) ||
                vine.PersistedPosition != _currentRoom.GetPackedPosition(target),
                "Vine Switch Hook must center, land and persist on the native update.");
        }
    }

}
