namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateAgesOverworldTorchRom()
    {
        // Ages has no $90:$02 producer. Stage a permanent PART $06 in group zero on Tokay Island.
        ReinitializeGameplayForValidation();
        LoadValidationRoom(0, 0xb9);
        _entities.Clear();
        _inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
        _inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
        _inventory.SelectSatchelSeeds(0);
        _inventory.EquipA(TreasureId.SeedSatchel);
        var start = PackedPosition(0x46);
        _player.WarpTo(start);
        _player.Face(Vector2I.Up);
        var app = new ApplicationValidationFixture(this);
        var state = new LightableTorchState();
        FailIf(!_entities.TryCreateLightableTorch(state, 0x36), "Ages group zero fixture could not allocate PART $06.");
        var rom = new BraceletRom(_currentRoom, start, ObjectDirection.Up, _inventory.ActiveRing);
        rom.LoadSave(_saveData);
        rom.InitializeWalkingAnimation();
        rom[0xcd00] = 1;
        rom[0xd0c0] = 1;
        rom[0xd0c1] = 6;
        rom[0xd0cb] = 0x38;
        rom[0xd0cd] = 0x68;
        for (int tick = 1; tick <= 50; tick++)
        {
            bool fire = tick == 9;
            app.Step(1, Vector2.Zero, held: fire ? ["attack"] : [], pressed: fire ? ["attack"] : []);
            rom.UpdateLinkItems(tick, fire ? 1 : 0, parts: true);
            rom.AdvanceChangedTiles();
            FailIf(state.LitCount != rom[0xcc8f] || (_entities.PartSlots.Resolve(0) != null) != (rom[0xd0c0] != 0) ||
                _currentRoom.GetPackedStorageMetatile(0x36) != rom[0xcf36],
                $"Ages PART $06 update {tick} lit {state.LitCount}/{rom[0xcc8f]}, tile ${_currentRoom.GetPackedStorageMetatile(0x36):x2}/${rom[0xcf36]:x2}.");
        }
        FailIf(rom[0xcf36] != 0xa1 || state.LitCount != 1, "Ages group zero PART $06 must light with tile $a1.");
    }
}
