
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom147Villager()
    {
        // villager.s:@initSubid07 runs checkNpcShouldExistAtGameStage once.
        // miscMan2.s:@data4 admits states $03-$07; the indexed script at $03
        // branches on wIsLinkedGame to TX_1403 or TX_1408.
        int[] texts = [0x1400, 0x1401, 0x1402, 0x1403, 0x1404, 0x1405, 0x1406, 0x1407];
        string[] sourceWords = ["", "", "", "Ambi's Palace", "flowing tears", "hope", "Princess Zelda", "Welcome"];
        foreach (bool batched in new[] { false, true })
        foreach (bool linked in new[] { false, true })
        foreach (int stage in Enumerable.Range(0, 8))
        {
            if (stage == 6 && !linked)
                continue;
            ReinitializeGameplayForValidation();
            SetNpcProgressStage(linked, stage);
            LoadValidationRoom(1, 0x47);
            var villager = _entities.Entities<NpcCharacter>().Single(n =>
                n.Record.Id == AgesInteractionId.MaleVillager && n.Record.SubId == 7);
            var allocated = _entities.EntityAdapters<NpcRoomEntity>().Single(actor => actor.Npc == villager);
            int slot = _entities.InteractionSlots.RequireIndex(allocated);
            bool present = stage >= 3;
            AssertNativeNpcAdmission(villager, slot, present);
            Vector2 placement = villager.Position;
            FailIf(AgesNpcStoryState.GetGameProgress2(_saveData) != stage ||
                placement != new Vector2(0x48, 0x48) ||
                villager.Record is not { Palette: 1, DefaultAnimation: 2 },
                $"Room 1:47 $3a:$07 state ${stage:x2} lost source placement, pose or @data4 gate.");
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            bool Exists() => _entities.Entities<NpcCharacter>().Any(n => n.Record.Id == 0x3a && n.Record.SubId == 7);
            FailIf(Exists() != present || present && (!villager.Active || !villager.Visible),
                $"Room 1:47 $3a:$07 did not execute its original state-zero admission for state ${stage:x2}.");
            if (!present)
            {
                FailIf(ReferenceEquals(_entities.InteractionSlots.At(slot), allocated) || _entities.BlocksLink(placement),
                    $"Room 1:47 $3a:$07 was interactive before state $03 (state ${stage:x2}).");
                _saveData.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
                StageNpcEssences(0x08);
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                FailIf(Exists(), "Room 1:47 $3a:$07 respawned without re-entry.");
                LoadValidationRoom(1, 0x47);
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                FailIf(!_entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x3a).Active,
                    "Room 1:47 $3a:$07 did not appear on state $03 re-entry.");
                continue;
            }
            int text = stage == 3 && linked ? 0x1408 : texts[stage];
            FailIf(villager.TextId != text ||
                (stage == 3 && linked
                    ? !villager.Message.Contains("no idea", StringComparison.Ordinal)
                    : !villager.Message.Contains(sourceWords[stage], StringComparison.Ordinal)) ||
                villager.ObjectCollisionBounds.Size != new Vector2(12, 12),
                $"Room 1:47 $3a:$07 lost source TX_{text:x4} or solid $06/$06 radii.");
            RepeatNpcConversation(villager, batched, $"Room 1:47 $3a:$07 TX_{text:x4}");
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
            _saveData.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame, false);
            _saveData.SetGlobalFlag(AgesGlobalFlag.SavedNayru, false);
            _saveData.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80, false);
            StageNpcEssences(0);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(!villager.Active || villager.TextId != text,
                "Room 1:47 $3a:$07 repeated its state-zero script selection during the visit.");
            LoadValidationRoom(1, 0x47);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(Exists(),
                "Room 1:47 $3a:$07 did not delete on state $00 re-entry.");
        }
        GD.Print("Validated room 1:47 $3a:$07 source stages $00-$07, linked TX_1408, room geometry, repeated dialogue and state-zero lifetime.");
    }
}
