namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareDungeonScriptTasSlot(GameplaySession session, Player player, BraceletRom rom, int at, string context)
    {
        var captured = TasObjectSlots.Capture(session, player, true).Slots["interaction"][(at >> 8) & 15];
        FailIf(captured.occupied != true, context + ": live native dungeon script has no captured owner.");
        foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
            ("state", 4), ("counter1", 6), ("counter2", 7) })
            FailIf(!captured.fields.TryGetValue(field, out var value) || value is not int actual || actual != rom[at + offset],
                context + $": dungeon script {field} differs from native.");
        FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != rom.Word(at + 12) ||
            Convert.ToInt32(captured.fields["y_fixed"]) != rom.Word(at + 10) ||
            captured.fields["visible"] is not bool visible || visible != ((rom[at + 0x1a] & 0x80) != 0),
            context + ": dungeon script native position/visibility differs.");
    }

    [Godot.IgnoreMember]
    private void ValidateSpiritsGraveTorchScriptRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(4, 0x1b, OracleSaveData.RoomFlag80, false);
            LoadValidationRoom(4, 0x1b);
            _player.WarpTo(new(88, 88));
            var script = _entities.EntityAdapters<AgesDungeonScriptRoomEntity>().Single();
            var rom = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, _inventory.ActiveRing);
            rom.LoadSave(_saveData);
            rom[0xcc2d] = 4; rom[0xcc39] = 1; rom[0xcd00] = 1;
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(4, 0x1b));
            int scriptSlot = 0xd040 + _entities.InteractionSlots.RequireIndex(script) * 256;
            FailIf(rom[scriptSlot+1] != 0x20 || rom[scriptSlot+2] != 4, "Source room must place its torch script in the same slot.");
            int update = 0;
            CompareDungeonScriptTasSlot(_gameplaySession!, _player, rom, scriptSlot, "Spirits Grave initial torch script");
            void Step()
            {
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                rom.AdvanceParts();
                rom.AdvanceInteractions(_entities.FrameCounter);
                rom.AdvanceChangedTiles();
                update++;
                if (!script.Finished)
                    CompareDungeonScriptTasSlot(_gameplaySession!, _player, rom, scriptSlot, $"Spirits Grave update {update}");
                for (int slot = 0; slot < 16; slot++)
                {
                    int address = 0xd0c0 + slot * 256;
                    bool nativeTorch = rom[address] != 0 && rom[address+1] == PartId.LightableTorch;
                    var torch = _entities.PartSlots.Resolve(slot) as LightableTorchRoomEntity;
                    FailIf(nativeTorch != (torch is not null) || torch is not null &&
                        (torch.Position != new Vector2(rom[address+13], rom[address+11]) ||
                         torch.Initialized != (rom[address+4] != 0)),
                        $"Torch script update {update}, slot ${address:x4}: native/clone torch presence, position or state differs.");
                }
                FailIf(script.Finished != (rom[scriptSlot] == 0) ||
                    _saveData.HasRoomFlag(4, 0x1b, OracleSaveData.RoomFlag80) != ((rom[0xc91b] & 0x80) != 0) ||
                    _currentRoom.GetPackedStorageMetatile(0x2b) != rom[0xcf2b],
                    $"Torch script update {update}: script lifetime, persisted flag or staircase differs.");
            }
            Step(); Step();
            var torches = _entities.Entities<LightableTorchRoomEntity>().ToArray();
            FailIf(torches.Length != 2, "Native scanner must create two torch parts.");
            foreach (var torch in torches)
            {
                int address = 0xd0c0 + _entities.PartSlots.RequireIndex(torch) * 256;
                // The normal shared ember collision publishes PART.var2a;
                // declare the corresponding admitted native hit before the next part visit.
                rom[address+0x2a] = 0x80 | ItemCollisionType.EmberSeed;
                FailIf(torch.ApplySeedHit(torch.CollisionBounds, torch.Position, ItemId.EmberSeed, new List<RoomEntitySpawn>()) != SeedHitResult.Consume,
                    "Shared torch rejected its original ember collision.");
                Step();
            }
            FailIf(rom[0xcc8f] != 2 || script.Finished,
                $"Both native torches must retire before the reward script finishes, lit {rom[0xcc8f]}, finished {script.Finished}.");
            // The original script yields through flag/sound/puff/tile commands
            // and terminates three updates after the second PART retires.
            Step(); Step(); Step();
            FailIf(rom[0xcf2b] != 0x45 || !script.Finished,
                $"The source torch count must reveal and persist the staircase on the original script visit, lit {rom[0xcc8f]}, tile ${rom[0xcf2b]:x2}, finished {script.Finished}.");

        }
    }

    [Godot.IgnoreMember]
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
