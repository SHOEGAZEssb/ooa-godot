namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTriggerChestScriptRom()
    {
        foreach (var (game, predicate, expected, dungeon, room, subId) in new[]
        {
            (OracleGame.Ages, TriggerPredicate.Exact, 1, 0x0d, 0x08, 0),
            (OracleGame.Ages, TriggerPredicate.BitSet, 0, 1, 0x16, 0),
            (OracleGame.Seasons, TriggerPredicate.Exact, 1, 1, 0x11, 2)
        })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var memory = entities.RuntimeState;
                entities.Clear();
                int triggers = predicate == TriggerPredicate.Exact ? 3 : 2;
                var script = new DungeonTriggerChestScriptRoomEntity(new(120, 88), memory, expected, 15,
                    () => triggers, () => false, () => false, _ => { }, () => { }, predicate, subId);
                entities.AddEntity(script);
                var rom = new DialogueRom(root._saveData);
                rom[memory.FieldAddress("wActiveGroup")] = 4;
                rom[memory.FieldAddress("wActiveRoom")] = (byte)room;
                rom[memory.FieldAddress("wDungeonIndex")] = (byte)dungeon;
                rom[memory.FieldAddress("wActiveTriggers")] = (byte)triggers;
                rom.AddNpc(2, 0x20, subId, 120, 88);
                var app = new ApplicationValidationFixture(root);
                // The exact predicate yields on equality, but checkflagset
                // continues to playsound on that visit. Both then use the
                // same original puff and 15-update wait instructions.
                int last = (predicate == TriggerPredicate.Exact ? 18 : 17) + 2;
                for (int tick = 0; tick <= last; tick++)
                {
                    if (tick == 1)
                    {
                        // A physical ENEMY alias can write this script's
                        // counter2. Both interpreter visits must elapse
                        // before the trigger can advance the command.
                        script.WriteCounter2Alias(2);
                        rom[0xd247] = 2;
                        triggers = predicate == TriggerPredicate.Exact ? 1 : 3;
                        rom[memory.FieldAddress("wActiveTriggers")] = (byte)triggers;
                    }
                    app.Step(1, Vector2.Zero, batched: batched);
                    rom.AdvanceTalkInteractions(0);
                    var puffs = entities.Entities<StationaryDebrisEffect>();
                    bool nativePuff = rom[0xd340] != 0 && rom[0xd341] == InteractionId.Puff;
                    FailIf(script.Finished || rom[0xd240] == 0 ||
                        script.Counter >= 0 && script.Counter != rom[0xd246] ||
                        (puffs.Count != 0) != nativePuff,
                        $"{game} {predicate}, update {tick}: native chest slot ${rom[0xd240]:x2}, counter {script.Counter}/{rom[0xd246]}, puff {puffs.Count}/{nativePuff}.");
                    var slot = TasObjectSlots.Capture(session, root._scene.Player, true).Slots["interaction"][2];
                    FailIf(slot.occupied != true, "Shared trigger chest physical allocation was not captured.");
                    foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("counter1", 6), ("counter2", 7) })
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[0xd240 + offset],
                            $"{game} {predicate}, update {tick}: native chest {field} {value}/{rom[0xd240 + offset]}.");
                    if (script.Counter >= 0)
                        FailIf(Convert.ToInt32(slot.fields["counter1"]) != rom[0xd246], "Shared trigger chest actual timer differs.");
                    FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != (rom[0xd24c] | rom[0xd24d] << 8) ||
                        Convert.ToInt32(slot.fields["y_fixed"]) != (rom[0xd24a] | rom[0xd24b] << 8),
                        "Shared trigger chest actual source coordinates differ.");
                    if (nativePuff)
                        FailIf(puffs.Count != 1 || entities.InteractionSlot(puffs[0]) != 3 ||
                            puffs[0].CurrentParameter != rom[0xd361] ||
                            puffs[0].NativeAnimationCounter != rom[0xd360],
                            $"{game} {predicate}, update {tick}: puff animation or physical slot differs.");
                }
                FailIf(script.Counter != 1 || rom[0xd246] != 1,
                    $"{game} {predicate}: full native wait must remain pending at counter1.");
            });
    }
}
