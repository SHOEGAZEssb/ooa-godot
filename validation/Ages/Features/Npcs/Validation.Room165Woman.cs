
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom165Woman()
    {
        // femaleVillager.s:@initSubid04 uses miscMan2.s:@data1's single
        // subid-$04 state ($01) and script-table entry TX_1501 in state zero.
        foreach (bool batched in new[] { false, true })
        foreach (bool linked in new[] { false, true })
        foreach (int stage in Enumerable.Range(0, 8))
        {
            if (stage == 6 && !linked)
                continue;
            ReinitializeGameplayForValidation();
            SetNpcProgressStage(linked, stage);
            LoadValidationRoom(1, 0x65);
            var woman = _entities.Entities<NpcCharacter>().Single(n =>
                n.Record.Id == AgesInteractionId.FemaleVillager && n.Record.SubId == 4);
            var allocated = _entities.EntityAdapters<NpcRoomEntity>().Single(actor => actor.Npc == woman);
            int slot = _entities.InteractionSlots.RequireIndex(allocated);
            bool present = stage == 1;
            AssertNativeNpcAdmission(woman, slot, present);
            Vector2 placement = woman.Position;
            FailIf(AgesNpcStoryState.GetGameProgress2(_saveData) != stage ||
                placement != new Vector2(0x28, 0x38) ||
                woman.Record is not { Palette: 2, DefaultAnimation: 2 },
                $"Room 1:65 $3b:$04 state ${stage:x2} lost source placement, pose or @data1 gate.");
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            bool Exists() => _entities.Entities<NpcCharacter>().Any(n => n.Record.Id == 0x3b && n.Record.SubId == 4);
            FailIf(Exists() != present || present && (!woman.Active || !woman.Visible),
                $"Room 1:65 $3b:$04 did not execute its original state-zero admission for state ${stage:x2}.");
            if (!present)
            {
                FailIf(ReferenceEquals(_entities.InteractionSlots.At(slot), allocated) || _entities.BlocksLink(placement),
                    $"Room 1:65 $3b:$04 remained interactive outside state $01 (state ${stage:x2}).");
                continue;
            }
            FailIf(woman.TextId != 0x1501 ||
                !woman.Message.Contains("My husband was", StringComparison.Ordinal) ||
                woman.ObjectCollisionBounds.Size != new Vector2(12, 12),
                "Room 1:65 $3b:$04 lost source TX_1501 or solid $06/$06 radii.");
            RepeatNpcConversation(woman, batched, "Room 1:65 $3b:$04 TX_1501");
            StageNpcEssences(0x08);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(!woman.Active || woman.TextId != 0x1501,
                "Room 1:65 $3b:$04 repeated its state-zero deletion gate during the visit.");
            LoadValidationRoom(1, 0x65);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(Exists(),
                "Room 1:65 $3b:$04 did not delete on state $02 re-entry.");
            StageNpcEssences(0x02);
            LoadValidationRoom(1, 0x65);
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(!_entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x3b).Active,
                "Room 1:65 $3b:$04 did not return on state $01 re-entry.");
        }
        GD.Print("Validated room 1:65 $3b:$04's sole progress state $01, TX_1501, room geometry, repeated dialogue and re-entry.");
    }
}
