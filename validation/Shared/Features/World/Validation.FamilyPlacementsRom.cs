namespace Oracles;

public sealed partial class ValidationRoot
{
    private static bool SetFamilyEssences(OracleSaveData save, byte essences)
    {
        const int offset = TreasureId.Essence / 8, mask = 1 << (TreasureId.Essence & 7);
        int flags = save.ReadField("wObtainedTreasureFlags", offset);
        bool changed = save.WriteField("wObtainedTreasureFlags",
            (byte)(essences == 0 ? flags & ~mask : flags | mask), offset);
        return save.WriteField("wEssencesObtained", essences) || changed;
    }

    [Godot.IgnoreMember]
    private void ValidateFamilyGrowthRom(OracleGame game)
    {
        const byte twoEssences = 0x03, bothRefills = 0x03;
        var save = OracleSaveData.CreateStandardGame(game);
        var memory = new OracleRuntimeState(game);
        int refillAddress = memory.FieldAddress("wSeedTreeRefilledBitset");
        int stageAddress = memory.FieldAddress("wChildStage");
        save.WriteField("wNextChildStage", 1);
        foreach (bool obtained in new[] { false, true })
        {
            // Stale bits alone must not qualify for the first growth threshold.
            SetFamilyEssences(save, obtained ? twoEssences : (byte)0);
            save.WriteField("wEssencesObtained", twoEssences);
            memory.SetField("wSeedTreeRefilledBitset", bothRefills);
            var rom = new DialogueRom(save);
            rom[refillAddress] = bothRefills;
            rom.AddNpc(2, InteractionId.BipinBlossomFamilySpawner, 0, 56, 88);
            rom.InitializeNpcInteractions();
            var variant = BipinBlossomFamilyStateResolver.SelectVariant(save, memory);
            FailIf(rom[stageAddress] != (obtained ? 1 : 0) || variant?.Stage != rom[stageAddress] ||
                memory.ReadField("wSeedTreeRefilledBitset") != rom[refillAddress],
                $"{game} $ac Essence flag {obtained}: expected ROM stage ${rom[stageAddress]:x2}, refill bits ${rom[refillAddress]:x2}.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateAgesFamilyPlacementsRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
        ValidateFamilyPlacementsRom(_saveData, _entities, room =>
        {
            LoadValidationRoom(2, room);
            StepGameplayUpdates(4, Vector2.Zero, batched: false);
        });
    }

    // Run $ac in the selected clean ROM. Compare the original five placement
    // bytes in slot order, independently of subsequent movement on screen.
    private void ValidateFamilyPlacementsRom(OracleSaveData save, RoomEntityManager entities,
        Action<int> enter, Action<int>? checkHouse = null)
    {
        const int firstSlot = 2, slotCount = 14, slotBase = 0xd040, slotStride = 0x100;
        const int id = 1, subId = 2, var03 = 3, y = 0x0b, x = 0x0d;
        bool ages = save.Game == OracleGame.Ages;
        ValidateFamilyGrowthRom(save.Game);
        int actors = 0;
        for (int stage = 0; stage <= 9; stage++)
        for (int personality = 0; personality < (stage < 4 ? 1 : stage < 7 ? 3 : 4); personality++)
        for (int side = 0; side < 2; side++)
        {
            save.WriteField("wChildStage", (byte)stage);
            save.WriteField("wNextChildStage", (byte)stage);
            save.WriteField("wChildPersonality", (byte)personality);
            entities.RuntimeState.SetField("wSeedTreeRefilledBitset", 0);
            int room = (ages ? 0xea : 0x92) + side;
            var rom = new DialogueRom(save);
            rom[entities.RuntimeState.FieldAddress("wActiveGroup")] = ages ? (byte)2 : (byte)3;
            rom[entities.RuntimeState.FieldAddress("wActiveRoom")] = (byte)room;
            rom[0xd00d] = 80;
            rom[0xd00b] = 101;
            int slot = firstSlot;
            if (!ages && side == 1)
            {
                rom.AddNpc(slot++, 0x4c, 1, 104, 40);
                rom.AddNpc(slot++, 0x4c, 1, 104, 56);
            }
            rom.AddNpc(slot, InteractionId.BipinBlossomFamilySpawner, side, 56, 88);
            rom.InitializeNpcInteractions();
            var expected = Enumerable.Range(firstSlot, slotCount).Select(index => slotBase + index * slotStride)
                .Where(address => rom[address] != 0 && rom[address + id] is 0x28 or 0x2b or 0x35)
                .Select(address => ((int)rom[address + id], (int)rom[address + subId], (int)rom[address + var03],
                    (int)rom[address + y], (int)rom[address + x])).ToArray();
            enter(room);
            var family = entities.EntityAdapters<FamilyActorRoomEntity>().ToArray();
            var actual = family.Select(actor => actor.Npc.Record).Select(row => (row.Id, row.SubId, row.Var03, row.Y, row.X));
            string context = $"{save.Game} house ${room:x2}, stage {stage}, personality {personality}";
            FailIf(!actual.SequenceEqual(expected),
                $"{context}: [{string.Join(',', actual)}] vs ROM [{string.Join(',', expected)}].");
            foreach (var actor in family)
            {
                var row = actor.Npc.Record;
                bool silent = row is { Id: InteractionId.Child, Var03: 0 };
                FailIf(!actor.Npc.Visible || actor.Npc.CurrentAnimationOpaquePixels == 0 || (actor.Script is null) != silent,
                    $"{context}: ${row.Id:x2}:${row.SubId:x2} presentation or script binding mismatch.");
            }
            actors += family.Length;
            checkHouse?.Invoke(side);
        }
        FailIf(actors != 72, $"Expected 72 {save.Game} household placements across the growth tables, saw {actors}.");
    }
}
