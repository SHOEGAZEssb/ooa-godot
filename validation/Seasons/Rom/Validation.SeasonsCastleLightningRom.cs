namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsOpeningLightningAllocationRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            var opening = s.StartOpening(SeasonsOpeningPhase.Imprisonment);
            foreach (int bits in new[] { 1, 0x10 })
            {
                s.Entities.Clear();
                var seed = s.Random.CaptureState();
                var native = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.SetNativeByte(0xff94, seed.Rng1); native.SetNativeByte(0xff95, seed.Rng2);
                native.SetResidentObjectGraphics(0, PartGraphicsHeaders.For(SeasonsGameContent.AssetRoot).Get(PartId.Lightning));
                var cpu = SomariaPrivate<LinkCollisionRom>(native, "_rom");
                const int data = 0xc300;
                native.SetNativeByte(data, (byte)bits); native.SetNativeByte(data+1, 0x70); native.SetNativeByte(data+2, 0x18);
                // The actual source cutscene helper receives HL pointing to
                // var03/Y/X and executes getFreePartSlot, not a staged page.
                cpu.Call(0x74b6, bank:3, dataAddress:data);
                typeof(SeasonsOpeningEvent).GetMethod("StrikeLightning", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic)!.Invoke(opening, [bits, new Vector2(0x18,0x70)]);
                var actor = s.Entities.EntityAdapters<LightningRoomEntity>().Single();
                int index = s.Entities.PartSlots.RequireIndex(actor), at = 0xd0c0+index*256;
                for (int visit = 0; visit < 3; visit++)
                {
                    var physical = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["part"][index];
                    foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("var03",3), ("state",4) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native.ReadNativeByte(at+offset),
                            $"Seasons actual opening lightning allocation {field} differs at visit {visit}.");
                    if (visit == 2)
                    {
                        FailIf(!physical.fields.TryGetValue("oam_flags", out var flags) || Convert.ToInt32(flags) != native.ReadNativeByte(at + 0x1c),
                            "The source lightning's visible render palette differs.");
                        break;
                    }
                    actor.UpdateFrame(new RoomEntityFrame(s.Link,s.FrameCounter,false), []);
                    native.AdvanceParts();
                }
            }
        });

    [Godot.IgnoreMember]
    private void ValidateSeasonsCastleLightningRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            var opening = s.StartOpening(SeasonsOpeningPhase.Imprisonment);
            opening.Screen.ScrollY = 0x10;
            s.Save.SetGlobalFlag(0x0a);
            s.Save.SetGlobalFlag(0x30, false);
            foreach (int subid in new[]{0, 1})
            {
                s.Entities.Clear();
                s.Random.RestoreState(s.Random.CaptureState() with { Rng1 = 1, Rng2 = 2 });
                var rng = s.Random.CaptureState();
                var rom = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing,
                    game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xff94, rng.Rng1);
                rom.SetNativeByte(0xff95, rng.Rng2);
                rom.SetNativeByte(0xc486, 0x10);
                var sounds = s.Sound.AttachPlayRequestAudit();
                var actor = s.Entities.TryAllocateInteraction(() =>
                    new SeasonsOpeningActor(s, 0x88, subid, Vector2.Zero, 0))!;
                int index = s.Entities.InteractionSlots.RequireIndex(actor);
                int page = rom.AllocateInteraction();
                rom.SetNativeByte(page + 1, 0x88);
                rom.SetNativeByte(page + 2, (byte)subid);
                FailIf(page != 0xd040 + index * 256, "Castle lightning physical allocation differs.");
                opening.Fade(false, fast: true);
                for (int visit = 0; visit < 380 && !actor.Finished; visit++)
                {
                    s.Memory.FrameCounter = unchecked((byte)visit);
                    rom.SetNativeByte(0xc4ab, (byte)(opening.Fading ? 1 : 0));
                    actor.AdvanceFrame();
                    rom.AdvanceInteractions(s.FrameCounter);
                    var slot = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][index];
                    FailIf(slot.occupied != (rom.ReadNativeByte(page) != 0), $"Castle lightning {subid} lifecycle differs at {visit}.");
                    if (slot.occupied == true)
                    {
                        void Check(string field, int offset)
                        {
                            FailIf(!slot.fields.TryGetValue(field, out var value) ||
                                Convert.ToInt32(value) != rom.ReadNativeByte(page + offset),
                                $"Castle lightning {subid}/{visit}: {field} {value}/{rom.ReadNativeByte(page + offset)}.");
                        }
                        Check("enabled", 0); Check("state", 4);
                        if (rom.ReadNativeByte(page + 4) != 0)
                        {
                            Check("substate", 5); Check("counter1", 6); Check("visible_flags", 0x1a);
                            if ((rom.ReadNativeByte(page + 0x1a) & 0x80) != 0) Check("oam_flags", 0x1c);
                            if (rom.ReadNativeByte(page + 5) != 0)
                            {
                                Check("counter2", 7); Check("var30", 0x30);
                                FailIf(!slot.fields.TryGetValue("related_obj2", out var cursor) ||
                                    Convert.ToInt32(cursor) != rom.Word(page + 0x18),
                                    $"Castle lightning {subid}/{visit}: actual table row cursor differs.");
                                if (rom.ReadNativeByte(page + 7) == 2 && rom.ReadNativeByte(page + 0x30) != 0)
                                {
                                    Check("anim_counter", 0x20); Check("anim_parameter", 0x21);
                                    FailIf(!slot.fields.TryGetValue("animation_pointer", out var animation) ||
                                        Convert.ToInt32(animation) != rom.Word(page + 0x22),
                                        $"Castle lightning {subid}/{visit}: actual animation cursor differs.");
                                }
                            }
                        }
                    }
                    if (slot.occupied == true && actor.Initialized)
                    {
                        bool visible = (rom.ReadNativeByte(page + 0x1a) & 0x80) != 0;
                        FailIf((bool)slot.fields["visible"] != visible ||
                            visible && (Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(page + 12) ||
                            Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(page + 10)),
                            $"Castle lightning {subid}/{visit}: visible position differs.");
                    }
                    var current = s.Random.CaptureState();
                    FailIf(current.Rng1 != rom.ReadNativeByte(0xff94) || current.Rng2 != rom.ReadNativeByte(0xff95) ||
                        current.Calls - rng.Calls != rom.RandomCalls || !sounds.Requests.SequenceEqual(rom.Sounds),
                        $"Castle lightning {subid}/{visit}: ordered RNG/cues differ.");
                    opening.AdvanceFade();
                }
            }
        });
}
