
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateFallingHoleMovementScratch()
    {
        int fixture = 0;
        foreach (bool centered in new[] { false, true })
        foreach (bool batch in RomHostSchedules(fixture++))
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4,0xa1); _entities.Clear();
            _inventory.EquipA(0); _inventory.EquipB(0);
            _player.WarpTo(new(120,40));
            var rom = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,2,120,40);
            rom.InitializeLinkGameplay(); rom.InitializeLinkWalkingAnimation();
            var effect = _entities.Spawn<FallingDownHoleEffect>(
                new FallingDownHoleSpawn(new(centered ? 88.25f : 86,88)));
            int slot = 0xd000+_entities.InteractionSlot(effect)*256+0x40;
            rom[slot] = 1; rom[slot+1] = 0x0f;
            rom[slot+0xb] = 88; rom[slot+0xd] = (byte)(centered ? 88 : 86);
            // observe the interaction phase before later terrain dispatch
            // reuses wTmpcec0. The native fixture ends at the object pass.
            byte[] observed = new byte[4];
            _entities.AddEntity(new ItemPhaseValidationEntity(() => {
                for (int i = 0; i < 4; i++)
                    observed[i] = _runtimeState.ReadWramByte(0xcec0+i);
            }));
            int updates = 0;
            void Stage()
            {
                for (int i = 0; i < 4; i++)
                {
                    _runtimeState.SetWramByte(0xcec0+i,0xa5);
                    rom[0xcec0+i] = 0xa5;
                }
                _runtimeState.SetWramByte(AgesWramAddress.wTmpcec0,0xff);
                rom[0xcec0] = 0xff;
            }
            Stage();
            StepSomariaMotionRom(rom,34,batch,afterUpdate:() => {
                updates++;
                for (int i = 0; i < 4; i++)
                    FailIf(observed[i] != rom[0xcec0+i],
                        $"INTERAC$0f scratch ${0xcec0+i:x4}, update{updates}, centered={centered}, batch={batch}: runtime=${observed[i]:x2}, native=${rom[0xcec0+i]:x2}.");
                FailIf(effect.Finished != (rom[slot] == 0) ||
                    !effect.Finished && (effect.PrecisePosition !=
                        new Vector2(rom.Word(slot+0xc)/256f,rom.Word(slot+0xa)/256f) ||
                        effect.CurrentParameter != rom[slot+0x21]),
                    $"INTERAC$0f native movement/animation/deletion differs on update{updates}.");
                if (!effect.Finished)
                {
                    var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                        .Slots["interaction"][_entities.InteractionSlot(effect)];
                    foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4),
                        ("speed",0x10), ("visible_flags",0x1a), ("anim_counter",0x20), ("anim_parameter",0x21) })
                        FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[slot + offset],
                            $"Falling hole actual {field} differs on update {updates}.");
                    if (effect.Initialized && effect.Visible)
                        FailIf(!captured.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette) != rom[slot+0x1c],
                            $"Falling hole actual OAM palette differs on update {updates}.");
                }
                // source state0 yields; state1 reaches parameter$ff after
                // 8/12/12 animations and deletes on the following update.
                if (updates == 33)
                    FailIf(effect.Finished || effect.CurrentParameter != 0xff ||
                        effect.PrecisePosition != new Vector2(centered ? 88 : 88.25f,88),
                        "INTERAC$0f must copy whole pixels, stop when high bytes center, and retain its terminal frame.");
                Stage();
            });
            FailIf(!effect.Finished,"INTERAC$0f must delete on update34 including its state0 yield.");
        }

        // The hole buffer belongs to INTERAC $0f's first dispatch, not
        // the allocation made by a thrown pot in ITEM_BRACELET.
        ReinitializeGameplayForValidation();
        LoadValidationRoom(2, 0x3e);
        _entities.Clear();
        _inventory.EquipA(0); _inventory.EquipB(0);
        _player.WarpTo(new(120, 40));
        var signalRom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 2, 120, 40);
        signalRom.InitializeLinkGameplay(); signalRom.InitializeLinkWalkingAnimation();
        for (int i = 0; i < 8; i++) signalRom[0xcfd8 + i] = 0xff;
        FallDownHoleEventBuffer.Clear(_runtimeState);
        var events = new List<ObjectFellInHoleKind>();
        Action<ObjectFellInHoleKind> observe = events.Add;
        _entities.ObjectFellInHole += observe;
        try
        {
            _entities.SpawnItemHazardEffect(new(88, 88), HazardType.Hole, ObjectFellInHoleKind.BraceletObject);
            var effect = _entities.Entities<FallingDownHoleEffect>().Single();
            int slot = 0xd000 + _entities.InteractionSlot(effect) * 256 + 0x40;
            signalRom[slot] = 1; signalRom[slot + 1] = 0x0f;
            signalRom[slot + 6] = 0; signalRom[slot + 7] = ItemId.Bracelet;
            signalRom[slot + 0xb] = 88; signalRom[slot + 0xd] = 88;
            FailIf(events.Count != 0 || signalRom[0xcfd8] != 0xff,
                "A newly allocated hole effect must not yet publish its event.");
            StepSomariaMotionRom(signalRom, 1, false);
            FailIf(!events.SequenceEqual([ObjectFellInHoleKind.BraceletObject]) ||
                signalRom[0xcfd8] != 0 || signalRom[0xcfd9] != ItemId.Bracelet,
                "INTERAC $0f must publish the original item type and ID on state0.");
            FailIf(Enumerable.Range(0xcfd8, 8).Any(at => _runtimeState.ReadWramByte(at) != signalRom[at]),
                "Clone must publish the original physical hole event bytes.");
            StepSomariaMotionRom(signalRom, 1, false);
            FailIf(events.Count != 1 || signalRom[0xcfda] != 0xff,
                "Later hole visits must not publish the same event again.");
            // Four physical entries, in publication order; the fifth must
            // not overwrite the first or the last. Patch also consumes this
            // same buffer; an unrecognized first entry is not skipped.
            foreach (var (kind, type, id) in new (ObjectFellInHoleKind, byte, byte)[]
            {
                (ObjectFellInHoleKind.PushBlock, 0x40, InteractionId.PushBlock),
                (ObjectFellInHoleKind.HarmlessHardhatBeetle, 0x80, AgesEnemyId.HarmlessHardhatBeetle),
                (ObjectFellInHoleKind.Bomb, 0, ItemId.Bomb),
                (ObjectFellInHoleKind.EmberSeed, 0, ItemId.EmberSeed)
            })
            {
                var spawned = _entities.Spawn<FallingDownHoleEffect>(new FallingDownHoleSpawn(
                    new(88, 88), ObjectKind: kind));
                int page = 0xd040 + _entities.InteractionSlot(spawned) * 256;
                signalRom[page] = 1; signalRom[page + 1] = 0x0f;
                signalRom[page + 6] = type; signalRom[page + 7] = id;
                signalRom[page + 0x0b] = 88; signalRom[page + 0x0d] = 88;
            }
            StepSomariaMotionRom(signalRom, 1, false);
            FailIf(Enumerable.Range(0xcfd8, 8).Any(at => _runtimeState.ReadWramByte(at) != signalRom[at]) ||
                signalRom[0xcfde] != 0 || signalRom[0xcfdf] != ItemId.Bomb ||
                FallDownHoleEventBuffer.FirstToiletReaction(_runtimeState) != 7,
                "The full native four-entry buffer must retain the first four original type/ID pairs.");
        }
        finally { _entities.ObjectFellInHole -= observe; }
    }
}
