
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePalaceStandingEscortSlotRom()
    {
        foreach (bool hasSeeds in new[] { false, true })
        foreach (bool completed in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            if (hasSeeds) _inventory.GiveTreasure(TreasureId.MysterySeeds, 0x20);
            _saveData.SetGlobalFlag(AgesGlobalFlag.Flag0b, completed);
            LoadValidationRoom(1, 0x46);
            _player.WarpTo(new(120,96));
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,120,96);
            native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xff70] = 0;
            var guard = _entities.EntityAdapters<ConditionalEventOwnedNpcRoomEntity>().Single(actor =>
                actor.Npc.Record is { Id: AgesInteractionId.Soldier, SubId: 0x0b });
            int index = _entities.InteractionSlots.RequireIndex(guard), address = 0xd040 + index*256;
            void Compare()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][index];
                FailIf((native[address] != 0) != (_entities.InteractionSlots.Resolve(index) == guard),
                    "Standing escort source admission differs.");
                if (native[address] == 0) return;
                foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                        $"Standing escort source {field} differs.");
            }
            Compare();
            _runtimeState.SetField("wScrollMode", 8); native[0xcd00] = 8;
            _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
            native.AdvanceInteractions(); Compare();
            FailIf((native[address] != 0) != (hasSeeds && !completed),
                "Standing escort must retain only the source-admitted physical page.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidatePalaceApproachRom()
    {
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _inventory.GiveTreasure(TreasureId.Sword, 1);
            _saveData.SetRoomFlag(0, 0x83, 0x80);
            LoadValidationRoom(1, 0x46); _inventory.EquipA(0); _inventory.EquipB(0);
            Vector2 start = Enumerable.Range(0x38, 0x30).Select(x => new Vector2(x, 0x60))
                .First(position => Enumerable.Range(0, 40).All(distance => !_collision.Collides(position + Vector2.Up * distance)));
            FailIf(_collision.Collides(start), "Palace approach $6b:$02 starts in solid geometry.");
            _player.WarpTo(start); _player.Face(Vector2I.Up);
            var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, (int)start.X, (int)start.Y)
                { CompanionDispatchEnabled = true };
            const int trigger = 0xd240;
            rom[trigger] = 1; rom[trigger + 1] = 0x6b; rom[trigger + 2] = 2;
            rom[trigger + 11] = 0x38; rom[trigger + 13] = 0x50;
            int update = 0, texts = 0, textHold = 0, generation = 0;
            bool sawProtection = false;
            var publication = new InteractionMovementPublication(_entities, _runtimeState);
            void Compare(int held, int angle)
            {
                rom.UpdateGameplay(0, held, angle, ++update,
                    beforeParts: () => InteractionMovementPublication.Seed(rom),
                    afterInteractions: () => publication.Compare(rom, "Palace approach $37:$01"));
                // Ralph queues state08 again on every eligible interaction
                // visit. Link consumes it before state01's text/$81 gate;
                // another request must not turn active state08 back into a
                // pending normal state or starve substate0 initialization.
                bool nativeNormal = rom[0xd004] == 1;
                FailIf(unchecked((byte)(int)_player.InvincibilityFrames) != rom[0xd02b],
                    $"Palace approach Link protection differs update={update}: port={_player.InvincibilityFrames}, ROM={rom[0xd02b]:x2}.");
                if (rom[0xd02b] == 0x80 && rom[0xcc8a] == 0x81)
                {
                    sawProtection = true;
                    FailIf(_player.InvincibilityFrames != -128 || _player.KnockbackFrames != 0,
                        $"Palace collision protection missing on update {update}.");
                }
                FailIf(_player.NativeNormalStateForInteraction != nativeNormal,
                    $"Palace state08 admission differs at update={update}, batch={batch}: native=${rom[0xd004]:x2}/${rom[0xd005]:x2}, portNormal={_player.NativeNormalStateForInteraction}, mask=${rom[0xcc8a]:x2}.");
                if (rom[0xd004] == 8 && rom[0xd005] == 1)
                    FailIf(_player.ScriptedLinkAnimationMode != 0x10,
                        $"Palace state08 substate0 must initialize walk mode before substate1 at update={update}, batch={batch}.");
                if (rom[0xd004] == 8)
                    FailIf(SomariaPrivate<int>(_player, "_forcedState08Phase") != rom[0xd005] + 2,
                        $"Repeated Palace requests must preserve source state08 substate ${rom[0xd005]:x2} at update={update}, batch={batch}.");
                FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != rom[0xcc8a] ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != rom[0xcc02] ||
                    _saveData.HasRoomFlag(1, 0x46, 0x40) != ((rom[0xc846] & 0x40) != 0),
                    $"Palace flag $40 must yield before restoring input/menu at update={update}, batch={batch}.");
                var ralph = _entities.EntityAdapters<PalaceApproachRoomEntity>().FirstOrDefault(actor => actor.IsRalph);
                int nativeRalph = Enumerable.Range(2, 14).Select(slot => 0xd040 + slot * 256)
                    .FirstOrDefault(slot => rom[slot] != 0 && rom[slot + 1] == 0x37 && rom[slot + 2] == 1);
                FailIf((ralph is not null) != (nativeRalph != 0), $"Palace approach Ralph allocation differs at update={update}, batch={batch}.");
                if (ralph is not null)
                    FailIf(ralph.Node.Position != new Vector2(rom.Word(nativeRalph + 12) / 256f, rom.Word(nativeRalph + 10) / 256f) ||
                        ralph.ZFixed != unchecked((short)rom.Word(nativeRalph + 14)),
                        $"Palace approach Ralph movement/jump differs at update={update}: port={ralph.Node.Position}/{ralph.ZFixed}, ROM={rom.Word(nativeRalph+12)/256f},{rom.Word(nativeRalph+10)/256f}/{unchecked((short)rom.Word(nativeRalph+14))}.");
                FailIf(_player.Position != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                    $"Palace approach Link control differs at update={update}, batch={batch}: port={_player.Position}, ROM={rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}.");
                if (rom.TextGeneration != generation)
                {
                    FailIf(++texts != 1 || rom.Word(0xcba2) != 0x2e08 || !_dialogue.IsOpen,
                        "Palace approach must show source TX_2a08 once.");
                    FailIf(!_dialogue.CurrentMessage.Contains("Wait here! I'm\ngoing!") ||
                        !_dialogue.CurrentMessage.Contains("NAYRU") || _dialogue.CurrentMessage.Contains("\\jump("),
                        "TX_2a08 must retain its TX_2a06 jump tail and formatting.");
                    generation = rom.TextGeneration; textHold = 3;
                }
                if (textHold > 0 && --textHold == 0) { _dialogue.Close(); rom[0xcba0] = 0; }
            }
            StepGameplayUpdates(40, Vector2.Up, ["move_up"], batched: batch, afterUpdate: () => Compare(0x40, 0));
            FailIf(!sawProtection, "Palace approach did not reach the ROM collision gate.");
            StepGameplayUpdates(450, Vector2.Zero, batched: batch, afterUpdate: () => Compare(0, 0xff));
            FailIf(texts != 1 || !_saveData.HasRoomFlag(1, 0x46, 0x40) || (rom[0xc846] & 0x40) == 0 ||
                _entities.RuntimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != 0 ||
                _entities.RuntimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != 0,
                "Palace approach must complete Ralph's dialogue, persist room flag$40 and release controls.");
            Vector2 releasedPosition = _player.Position;
            StepGameplayUpdates(8, Vector2.Down, ["move_down"], batched: batch, afterUpdate: () => Compare(0x80, 16));
            FailIf(_player.Position != releasedPosition + Vector2.Down * 8 || _player.ScriptedLinkAnimationMode.HasValue ||
                _player.LinkAnimationCounter != rom[0xd020],
                $"Ralph $37:$01 must restore ordinary walking animation after completion, batch={batch}.");
            ValidatePalacePostRalphSword(rom, batch, "Ralph $37:$01");
            FailIf(publication.Publications < 30, "Palace approach movement publication was not exercised.");
            LoadValidationRoom(1, 0x46);
            StepGameplayUpdates(2, Vector2.Zero, batched: batch);
            FailIf(_entities.EntityAdapters<PalaceApproachRoomEntity>().Any(), "Completed palace approach repeats on re-entry.");
        }
        foreach (bool batched in new[] { false, true })
        foreach (int cancelAt in new[] { 31, 33, 100 })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(0, 0x83, 0x80);
            LoadValidationRoom(1, 0x46);
            Vector2 start = Enumerable.Range(0x38, 0x30).Select(x => new Vector2(x, 0x60))
                .First(position => Enumerable.Range(0, 40).All(distance => !_collision.Collides(position + Vector2.Up * distance)));
            _player.WarpTo(start); _player.Face(Vector2I.Up);
            StepGameplayUpdates(cancelAt, Vector2.Up, ["move_up"], batched: batched);
            FailIf(!_player.CutsceneControlled || _saveData.HasRoomFlag(1, 0x46, 0x40),
                $"Palace cancellation fixture must reach pending/initialized/repeated state08 at update {cancelAt}.");
            if (cancelAt > 31)
            {
                _player.EndCutsceneControl();
                _player.EndCutsceneControl();
                FailIf(_player.NativeNormalStateForInteraction,
                    "Repeated owner release must leave active state08 for Link's later dispatch.");
            }
            LoadValidationRoom(4, 0xa1);
            StepGameplayUpdates(3, Vector2.Zero, batched: batched);
            FailIf(!_player.NativeNormalStateForInteraction || _player.CutsceneControlled ||
                _player.ScriptedLinkAnimationMode.HasValue || _saveData.HasRoomFlag(1, 0x46, 0x40),
                $"Room cancellation at update {cancelAt} must clear active and queued state08 without completing the Palace approach.");
            LoadValidationRoom(1, 0x46);
            _player.WarpTo(start); _player.Face(Vector2I.Up);
            StepGameplayUpdates(40, Vector2.Up, ["move_up"], batched: batched);
            FailIf(_player.NativeNormalStateForInteraction || !_player.CutsceneControlled,
                "An unfinished Palace approach must accept a fresh state08 request after room cancellation.");
        }
        ReinitializeGameplayForValidation();
        LoadValidationRoom(1, 0x46);
        StepGameplayUpdates(2, Vector2.Zero);
        FailIf(_entities.EntityAdapters<PalaceApproachRoomEntity>().Any(),
            "Palace Ralph approach must not start before Ambi's Bomb reward (present room $83 flag$80).");
    }
}
