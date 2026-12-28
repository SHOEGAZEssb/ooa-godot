
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom168Woman()
    {
        // femaleVillager.s:@initSubid03 selects the eight-entry script table
        // once; miscMan2.s:@data1 excludes only getGameProgress_2 state $01.
        int[] texts = [0x1500, 0x1501, 0x1502, 0x1503, 0x1504, 0x1505, 0x1508, 0x1507];
        string[] sourceWords = ["village elder", "", "prison", "nervous", "Strange things", "can't move", "peaceful days", "nice again"];
        foreach (bool batched in new[] { false, true })
        foreach (bool linked in new[] { false, true })
        foreach (int stage in Enumerable.Range(0, 8))
        {
            if (stage == 6 && !linked)
                continue;
            ReinitializeGameplayForValidation();
            SetNpcProgressStage(linked, stage);
            LoadValidationRoom(1, 0x68);
            var woman = _entities.Entities<NpcCharacter>().Single(n =>
                n.Record.Id == AgesInteractionId.FemaleVillager && n.Record.SubId == 3);
            var allocated = _entities.EntityAdapters<NpcRoomEntity>().Single(actor => actor.Npc == woman);
            int slot = _entities.InteractionSlots.RequireIndex(allocated);
            bool present = stage != 1;
            AssertNativeNpcAdmission(woman, slot, present);
            Vector2 placement = woman.Position;
            FailIf(AgesNpcStoryState.GetGameProgress2(_saveData) != stage ||
                placement != new Vector2(0x68, 0x68) ||
                woman.Record is not { Palette: 2, DefaultAnimation: 2 },
                $"Room 1:68 $3b:$03 state ${stage:x2} lost source placement, pose or @data1 gate.");
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            bool Exists() => _entities.Entities<NpcCharacter>().Any(n => n.Record.Id == 0x3b && n.Record.SubId == 3);
            FailIf(Exists() != present || present && (!woman.Active || !woman.Visible),
                $"Room 1:68 $3b:$03 did not execute its original state-zero admission for state ${stage:x2}.");
            if (!present)
            {
                FailIf(ReferenceEquals(_entities.InteractionSlots.At(slot), allocated) || _entities.BlocksLink(placement),
                    "Room 1:68 $3b:$03 was interactive in excluded state $01.");
                StageNpcEssences(0x08);
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                FailIf(Exists(), "Room 1:68 $3b:$03 respawned without re-entry.");
                LoadValidationRoom(1, 0x68);
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                FailIf(!_entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x3b).Active,
                    "Room 1:68 $3b:$03 did not appear on state $02 re-entry.");
                continue;
            }
            int text = texts[stage];
            FailIf(woman.TextId != text ||
                !woman.Message.Contains(sourceWords[stage], StringComparison.Ordinal) ||
                woman.ObjectCollisionBounds.Size != new Vector2(12, 12),
                $"Room 1:68 $3b:$03 lost source TX_{text:x4} or solid $06/$06 radii.");
            RepeatNpcConversation(woman, batched, $"Room 1:68 $3b:$03 TX_{text:x4}");
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
            _saveData.SetGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame, false);
            _saveData.SetGlobalFlag(AgesGlobalFlag.SavedNayru, false);
            _saveData.SetRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80, false);
            StageNpcEssences(0x02);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(!woman.Active || woman.TextId != text,
                "Room 1:68 $3b:$03 repeated its state-zero selection during the visit.");
            LoadValidationRoom(1, 0x68);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(Exists(),
                "Room 1:68 $3b:$03 did not delete on state $01 re-entry.");
        }
        GD.Print("Validated room 1:68 $3b:$03 across getGameProgress_2 states $00-$07, source TX_1500-$1508, geometry, repeats and state-zero lifetime.");
    }
}
