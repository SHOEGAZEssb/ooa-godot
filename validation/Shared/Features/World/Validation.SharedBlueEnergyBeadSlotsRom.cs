namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBlueEnergyBeadSlotsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool outward in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                var center = new Vector2(88, 72);
                const byte duration = 90;
                var beads = world.CreateEnergySwirl(center, duration, outward);
                FailIf(beads.Count != 8, $"{game}: native swirl requires eight physical parts.");
                var native = new BraceletRom(session.Rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(session.Rooms.SaveData);
                native[0xcd00] = 1;
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                var nativeCalls = native.RandomCalls;
                // Declared original createEnergySwirl allocation footprint;
                // independently execute both games' real part handlers.
                for (int index = 0; index < 8; index++)
                {
                    int at = 0xd0c0 + index * 256;
                    FailIf(!ReferenceEquals(world.PartSlots.Resolve(index), beads[index]) || beads[index].Index != 7 - index,
                        $"{game}: swirl allocation order differs.");
                    native[at] = 1; native[at + 1] = 0x53; native[at + 3] = (byte)(7 - index);
                    native[at + 6] = duration;
                    native[at + 0x30] = 72; native[at + 0x31] = 88; native[at + 0x32] = outward ? (byte)1 : (byte)0;
                }
                bool sawFlight = false, sawRestart = false, sawHidden = false;
                void Compare(int update)
                {
                    var slots = TasObjectSlots.Capture(session, player, true).Slots["part"];
                    for (int index = 0; index < 8; index++)
                    {
                        int at = slots[index].address;
                        var slot = slots[index];
                        FailIf(slot.occupied != (native[at] != 0), $"{game}: PART $53 lifetime differs on visit {update}.");
                        if (native[at] == 0) continue;
                        foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2),
                            ("var03", 3), ("state", 4), ("substate", 5), ("counter1", 6), ("counter2", 7),
                            ("direction", 8), ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21),
                            ("var30", 0x30), ("var31", 0x31), ("var32", 0x32) })
                            FailIf(!slot.fields.TryGetValue(field, out var value) || value is not int actual || actual != native[at + offset],
                                $"{game}: PART $53 slot {at:x4} {field} differs on visit {update}: {value}/{native[at + offset]}.");
                        if (native[at + 4] != 0)
                            FailIf(!slot.fields.TryGetValue("animation_pointer", out var cursor) ||
                                cursor is not int pointer || pointer != native.Word(at + 0x22),
                                $"{game}: PART $53 source cursor differs on visit {update}.");
                        bool visible = slot.fields["visible"] is bool observed && observed;
                        if (visible && native[at + 4] != 0)
                            FailIf(!slot.fields.TryGetValue("oam_flags", out var flags) || flags is not int palette ||
                                palette != native[at + 0x1c],
                                $"{game}: PART $53 actual render palette differs on visit {update}: {flags}/{native[at + 0x1c]}.");
                        FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != native.Word(at + 12) ||
                            Convert.ToInt32(slot.fields["y_fixed"]) != native.Word(at + 10) ||
                            slot.fields["visible"] is not bool || visible != ((native[at + 0x1a] & 0x80) != 0),
                            $"{game}: PART $53 position/visibility differs on visit {update}.");
                        if (index == 0)
                        {
                            if (sawFlight && !visible) sawHidden = true;
                            if (sawHidden && visible) sawRestart = true;
                            sawFlight |= visible;
                        }
                    }
                    var current = world.Random.CaptureState();
                    FailIf(current.Rng1 != native[0xff94] || current.Rng2 != native[0xff95] ||
                        current.Calls - seed.Calls != native.RandomCalls - nativeCalls,
                        $"{game}: PART $53 delay RNG differs on visit {update}.");
                }
                Compare(0);
                var app = new ApplicationValidationFixture(root);
                for (int update = 1; update <= duration + 2; update++)
                {
                    // Outward swirl uses the shared native delete flag;
                    // inward swirl naturally expires at the duration boundary.
                    if (outward && update == 75)
                    {
                        int address = BlueEnergyBeadDatabase.For(session.Rooms.AssetRoot).DeleteAddress;
                        world.RuntimeState.SetWramByte(address, 1);
                        native.SetNativeByte(address, 1);
                    }
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native[0xcc00] = (byte)world.FrameCounter;
                    native.AdvanceParts();
                    Compare(update);
                }
                FailIf(!sawFlight || !sawRestart || beads.Any(bead => !bead.Finished),
                    $"{game}: original swirl must exercise flight, restart and retirement.");
            });
    }
}
