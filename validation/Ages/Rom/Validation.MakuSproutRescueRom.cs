namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateMakuSproutRescueRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        {
            ReplayMakuSproutRescue(batched, statue: false);
            ReplayMakuSproutRescue(batched, statue: true);
        }
    }

    private void ReplayMakuSproutRescue(bool batched, bool statue)
    {
        const int group = 1, room = 0x38, controller = 0xd440, counter = 6, menu = 0xcc02;
        // $6b:$15 normally deletes itself between the sprout and the controller.
        // the finished-game fixture keeps it to exercise the other allocation order.
        int moblinA = statue ? 0xd540 : 0xd340, moblinB = statue ? 0xd640 : 0xd540;
        const int scriptPtr = 0x18, bigBuffer = 0xc300, rescueScript = 0x6be7, beforeSignal = 0x6c34, waitForNine = 0x7950;
        const int count = 0xcdd1, signal = 0xcfc0, disabled = 0xcc8a, transitions = 0xcc91;
        const int link = 0xd000, weapon = 0xd600, firstEnemy = 0xd080, firstPart = 0xd0c0, stride = 256;
        const int id = 1, subId = 2, state = 4, y = 10, x = 12, hp = 0x29, contact = 0x2a, recoil = 0x2d;
        const int textActive = 0xcba0, textIndex = 0xcba2, saved = 0xc6d2, savedMask = 4, gateFlags = 0xc838;
        const int attack = 1, left = 0x20, up = 0x40, down = 0x80, puffId = 2, timeout = 900;
        const int beforeBattle = 8, bothEnemies = 2, hitBit = 0x80, textOffset = 0x400;
        string scenario = $"Ages $1:$38 statue={statue} batched={batched}";
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, statue);
        _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved, false);
        _saveData.SetMakuTreeState(1);
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag80, false);
        _inventory.GiveTreasure(TreasureId.Sword, 1);
        _inventory.EquipA(TreasureId.Sword);
        _inventory.EquipB(0);
        _saveData.WriteField("wActiveRing", (byte)RingId.DoubleEdged);
        LoadValidationRoom(group, room);
        var rescue = _roomEvents.Get<MakuSproutRescueEvent>();
        var data = rescue.Database;
        _player.WarpTo(new(104, 64));
        _player.Face(Vector2I.Up);
        var rom = SharedNativeEnemyReference(_rooms, _player, EnemyId.MaskedMoblin);
        rom[0xcbca] = 0;
        rom[0xcd00] = 1;
        rom[link + 8] = rom[link + 9] = 0;
        rom.InitializeWalkingAnimation();
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(_rooms.AssetRoot).Root(group, room));
        CompareOpeningSlots("placement");
        Application.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            rom.AdvanceInteractions(_entities.FrameCounter);
            CompareOpeningSlots("first visit");
        });
        FailIf(!rescue.HasState || rom[controller + id] != 0x6b || rom[controller + subId] != 4 ||
            rom[moblinA + id] != 0x96 || rom[moblinB + id] != 0x96 ||
            rom[moblinA + subId] != 0 || rom[moblinB + subId] != 1,
            $"{scenario} missing placed rescue actors.");
        // The reused earlier slot may initialize only on its next native visit.
        Application.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            rom.AdvanceInteractions(_entities.FrameCounter);
            CompareOpeningSlots("second visit");
        });

        void CompareOpeningSlots(string visit)
        {
            for (int slot = 2; slot < 16; slot++)
            {
                int address = 0xd040 + slot * stride;
                var owner = _entities.InteractionSlots.Resolve(slot);
                FailIf((owner is not null) != (rom[address] != 0),
                    $"{scenario} {visit}: slot ${address:x4} occupancy differs.");
                if (owner is not NativeNpcRoomEntity actor) continue;
                foreach (int offset in new[] { 0x40, 0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49, 0x4a, 0x4b, 0x4c, 0x4d })
                    FailIf(actor.ReadByte(offset) != rom[address + offset - 0x40],
                        $"{scenario} {visit}: slot ${address:x4} offset ${offset:x2} differs, runtime ${actor.ReadByte(offset):x2} vs ROM ${rom[address + offset - 0x40]:x2}.");
                if (!actor.NativeInitializationPending && actor.Npc.Record.Id == 0x88 &&
                    (rom[address+0x1a] & 0x80) != 0)
                {
                    var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slot].fields;
                    FailIf(!fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette) != rom[address+0x1c],
                        $"{scenario} {visit}: Maku Sprout actual render palette {palette}/{rom[address+0x1c]}.");
                }
                if (!actor.NativeInitializationPending && !actor.Npc.IsLogicOnly)
                    FailIf(actor.Npc.NativeDrawFlags != rom[address + 0x1a] ||
                        actor.Npc.CurrentAnimationCounter != rom[address + 0x20] ||
                        actor.Npc.CurrentAnimationParameter != rom[address + 0x21],
                        $"{scenario} {visit}: slot ${address:x4} animation or draw flags differ.");
            }
        }
        // follow the copied controller through the initial $e7 and the following state signal.
        const byte initialGate = 0x52;
        int openingUpdate = 0;
        Application.StepLogicalUpdates(68, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            rom.AdvanceInteractions(_entities.FrameCounter);
            rom.AdvanceChangedTiles();
            CompareOpeningSlots($"opening {openingUpdate}");
            FailIf(_currentRoom.GetPackedStorageMetatile(initialGate) != rom[0xcf00 + initialGate] ||
                _currentRoom.GetTerrainInfo(PackedPosition(initialGate)).Collision != rom[0xce00 + initialGate] ||
                rescue.CutsceneState != rom[signal] || _rooms.PendingTileGraphics != ((rom[0xcce0] - rom[0xccdf]) & 31),
                $"{scenario} opening update {openingUpdate} initial gate or script signal differs.");
            openingUpdate++;
        });
        FailIf(rom[0xcf00 + initialGate] != 0xf9 || rom[signal] == 0, "Maku Sprout never cleared the initial gate.");
        ((ICutsceneCommandHost)rescue).WriteMemory("CutsceneState", beforeBattle);
        rom[signal] = beforeBattle;
        var runner = SomariaPrivate<CutsceneCommandRunner>(rescue, "_controllerRunner");
        runner.Start(data.Controller, 29);
        SomariaPrivate<CutsceneCommandRunner>(rescue, "_leftRunner").Start(data.MoblinLeft, 17);
        SomariaPrivate<CutsceneCommandRunner>(rescue, "_rightRunner").Start(data.MoblinRight, 18);
        rom.Word(controller + scriptPtr, bigBuffer + beforeSignal - rescueScript);
        rom.Word(moblinA + scriptPtr, waitForNine);
        rom.Word(moblinB + scriptPtr, waitForNine);
        rom[controller + counter] = 0;
        var seed = _random.CaptureState() with { Rng1 = 0x34, Rng2 = 0x12 };
        _random.RestoreState(seed);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        int update = 0, keys = 0, deaths = 0, priorPuffs = 0, hits = 0;
        Check("initial count", _entities.RoomEnemyCount, 0);
        // $09 is published at +41. checkmemoryeq yields, then each $96 calls its spawn helper.
        Step(42);
        Check("first spawn", rom[count], statue ? bothEnemies : 1);
        Step(3);
        Check("battle count", rom[count], bothEnemies);
        Check("battle unlocked", rom[disabled], 0);
        if (statue) return;

        Step(1, attack);
        ReadText(0x05d1);
        Step(14, left);
        Step(1, up);
        Step(1, attack);
        ReadText(0x05d2);
        ReadText(0x05d3);
        ReadText(0x05d6);
        ReadText(0x05d4, down);
        Step(2, down);
        FailIf(deaths != bothEnemies || hits != bothEnemies || rescue.Stage != MakuSproutRescueEventStage.Completed ||
            _player.CutsceneControlled || rescue.BlocksGameplay || rescue.ScreenTransitionsDisabled ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.MakuTreeSaved) || !_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlag80),
            $"{scenario} incomplete release at {update}, hits={hits}, puffs={deaths}.");

        void ReadText(int expected, int input = 0)
        {
            while (rom[textActive] == 0 && update < timeout) Step(1, input);
            FailIf(rom[textActive] == 0, $"{scenario} timed out waiting for TX_{expected:x4} at {update}.");
            Check("text", rom.Word(textIndex) - textOffset, expected);
            Check("source text", _dialogue.SourceTextId ?? -1, expected);
            _dialogue.Close();
            rom[textActive] = 0;
        }

        void Step(int ticks, int input = 0)
        {
            keys = input;
            string[] buttons = keys == attack ? ["attack"] : [];
            var movement = keys switch { left => Vector2.Left, up => Vector2.Up, down => Vector2.Down, _ => Vector2.Zero };
            Application.StepLogicalUpdates(ticks, movement, buttons, buttons, batched, Compare);
        }

        void Check(string field, int actual, int expected) =>
            FailIf(actual != expected, $"{scenario} update {update} {field} ${actual:x2}/expected ${expected:x2}, ROM script ${rom.Word(controller + scriptPtr):x4}.");

        void Compare()
        {
            update++;
            rom.UpdateCombatFrame(_entities.FrameCounter, keys, interactions: true);
            Check("signal", rescue.CutsceneState, rom[signal]);
            Check("menu", _runtimeState.ReadField("wMenuDisabled"), rom[menu]);
            Check("controller wait", runner.NativeCounter1, rom[controller + counter]);
            Check("controller active", rescue.HasState ? 1 : 0, rom[controller] != 0 ? 1 : 0);
            Check("Link X", (int)_player.Position.X, rom[link + x + 1]);
            Check("Link Y", (int)_player.Position.Y, rom[link + y + 1]);
            Check("count", _entities.RoomEnemyCount, rom[count]);
            Check("objects", _runtimeState.ReadField("wDisabledObjects"), rom[disabled]);
            Check("transitions", rescue.ScreenTransitionsDisabled ? 1 : 0, rom[transitions]);
            Check("gate", _saveData.GetRoomFlags(group, room) & 0x80, rom[gateFlags] & 0x80);
            Check("saved", _saveData.HasGlobalFlag(AgesGlobalFlag.MakuTreeSaved) ? savedMask : 0, rom[saved] & savedMask);
            Check("sword", _player.IsAttacking ? 1 : 0, rom[weapon] != 0 ? 1 : 0);
            Check("contact", (byte)_player.PendingSwordContact, rom[weapon + contact]);
            for (int slot = 0; slot < bothEnemies; slot++)
            {
                int page = firstEnemy + slot * stride;
                var enemy = _entities.EnemySlots.At(slot)?.PresentationNode as ArrowMoblinCharacter;
                Check($"slot {slot}", enemy?.Record.Id ?? 0, rom[page] != 0 ? rom[page + id] : 0);
                if (enemy == null) continue;
                Check("subid", enemy.Record.SubId, rom[page + subId]);
                Check("script-spawned enabled", (int?)_entities.EnemySlots.ReadPublishedEnabled(_entities.EnemySlots.At(slot)!) ?? -1, rom[page]);
                Check("initialization", enemy.InitializationPending ? 0 : 1, rom[page + state] == 0 ? 0 : 1);
                Check("X", (int)enemy.Position.X, rom[page + x + 1]);
                Check("Y", (int)enemy.Position.Y, rom[page + y + 1]);
                if (enemy.InitializationPending) continue;
                Check("HP", enemy.Health, rom[page + hp]);
                Check("hit", enemy.NativeHitPending ? hitBit : 0, rom[page + contact] & hitBit);
                Check("recoil", enemy.KnockbackCounter, rom[page + recoil]);
                if (enemy.NativeHitPending && _player.IsAttacking) hits++;
            }
            int puffs = 0;
            for (int slot = 0; slot < PartSlotPool.Capacity; slot++)
            {
                int part = firstPart + slot * stride;
                bool puff = rom[part] != 0 && rom[part + id] == puffId;
                Check($"puff {slot}", _entities.PartSlots.Resolve(slot) is DeathPuffRoomEntity ? 1 : 0, puff ? 1 : 0);
                if (puff)
                {
                    puffs++;
                    Check($"puff enabled {slot}", (int?)_entities.PartSlots.ReadPublishedEnabled(_entities.PartSlots.Resolve(slot)!) ?? -1, rom[part]);
                }
            }
            if (priorPuffs > puffs)
            {
                deaths++;
                Check("count on puff expiry", rom[count], bothEnemies - deaths);
                // checknoenemies yields on the last puff's expiry, before wait 20 starts.
                if (deaths == bothEnemies)
                    FailIf(runner.CurrentCommand is not CutsceneWaitCommand { Frames: 20 } || runner.CurrentCommandUpdates != 0,
                        $"{scenario} final puff did not release the controller on update {update}.");
            }
            priorPuffs = puffs;
            Check("dialogue", _dialogue.IsOpen ? 1 : 0, rom[textActive] != 0 ? 1 : 0);
        }
    }
}
