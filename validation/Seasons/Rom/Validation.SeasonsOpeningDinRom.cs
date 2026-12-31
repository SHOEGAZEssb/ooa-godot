namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsOpeningDinRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            s.LoadRoom(0xa7, 0, spawn: false);
            s.Entities.Clear();
            s.StartOpening(SeasonsOpeningPhase.Forest);
            s.Save.SetRoomFlag(0, 0xa7, 0x40, false);
            s.Link.SetScriptedPosition(new(0x48, 0x48));
            foreach (int subid in new[] { 6, 9 })
            {
                s.Entities.Clear();
                var actor = s.Entities.TryAllocateInteraction(() =>
                    new SeasonsOpeningActor(s, 0xa5, subid, new(0x48, 0x10), 0))!;
                int index = s.Entities.InteractionSlots.RequireIndex(actor);
                var rom = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing,
                    game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc49, 0); rom.SetNativeByte(0xcc4c, 0xa7);
                rom.SetNativeByte(0xd00f, 0);
                int page = rom.AllocateInteraction();
                rom.SetNativeByte(page + 1, 0xa5); rom.SetNativeByte(page + 2, (byte)subid);
                rom.SetNativeByte(page + 0xb, 0x10); rom.SetNativeByte(page + 0xd, 0x48);
                FailIf(page != 0xd040 + index * 256, "Opening Din physical allocation differs.");
                int limit = subid == 6 ? 65 : 500;
                for (int visit = 0; visit < limit; visit++)
                {
                    s.Memory.FrameCounter = unchecked((byte)visit);
                    actor.AdvanceFrame();
                    rom.AdvanceInteractions(s.FrameCounter);
                    var slot = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][index];
                    FailIf(slot.occupied != (rom.ReadNativeByte(page) != 0), $"Opening Din {subid}/{visit}: lifecycle differs.");
                    if (slot.occupied != true) break;
                    void Check(string field, int offset)
                    {
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom.ReadNativeByte(page + offset),
                            $"Opening Din {subid}/{visit}: {field} {value}/{rom.ReadNativeByte(page + offset)}.");
                    }
                    Check("enabled", 0); Check("state", 4); Check("visible_flags", 0x1a);
                    Check("anim_counter", 0x20); Check("anim_parameter", 0x21);
                    FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(page + 12) ||
                        Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(page + 10) ||
                        Convert.ToInt32(slot.fields["z_fixed"]) != unchecked((short)rom.Word(page + 14)),
                        $"Opening Din {subid}/{visit}: actual XYZ differs.");
                    if (subid == 9)
                    {
                        Check("var38", 0x38); Check("counter1", 6);
                        if (rom.ReadNativeByte(page + 7) != 0)
                        { Check("counter2", 7); Check("angle", 9); Check("speed", 0x10); }
                        if (rom.Word(page + 14) != 0)
                            FailIf(Convert.ToInt32(slot.fields["speed_z"]) != unchecked((short)rom.Word(page + 0x14)),
                                $"Forest Din {visit}: actual jump velocity differs.");
                        bool ended = (rom.ReadNativeByte(0xc7a7) & 0x40) != 0;
                        FailIf(ended != ((s.Save.GetRoomFlags(0, 0xa7) & 0x40) != 0),
                            $"Forest Din {visit}: actual script completion differs.");
                        if (ended) break;
                    }
                }
            }
        });
}
