namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsOpeningLinkRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            s.LoadRoom(0xa7, 0, spawn: false);
            s.Entities.Clear();
            s.StartOpening(SeasonsOpeningPhase.Forest);
            foreach (bool dance in new[] { true, false })
            {
                var opening = new SeasonsOpeningLink(s);
                s.Signal(0, dance ? 1 : 0); // source state1 initially waits for the scene.
                var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                SeasonsOpeningActor? partner = null;
                if (dance)
                {
                    // Establish the original normal Link appearance before the
                    // source dance handoff clears only the dispatch payload.
                    s.Link.InitializeNativeLinkCollisionProperties();
                    s.Link.PublishNativeLinkVisibility(0xc1);
                    rom[0xd000] = 3;
                    rom.Call(0x41b5, bank: 5, objectPage: 0xd0);
                    rom.Call(0x1dfa, bank: 0, objectPage: 0xd0);
                    // Stage an allocated Din at her fade-complete transition, not
                    // the unrelated special-object slot D1. Execute the actual
                    // source page handoff; avoid unrelated graphics DMA in this fixture.
                    partner = s.ActiveOpening.Spawn(0x4e, 6, new(0x60, 0x30))!;
                    int page = 0xd0 + partner.Slot, address = (page << 8) | 0x40;
                    for (int slot = 2; slot <= partner.Slot; slot++) rom.Call(0x3ac6, bank: 0);
                    FailIf(rom[address] != 1, "Native Din dance slot must be allocated.");
                    rom[address + 1] = 0x4e; rom[address + 2] = 6;
                    rom[address + 4] = 1; rom[address + 5] = 2;
                    rom[address + 0x0b] = 0x30; rom[address + 0x0d] = 0x60;
                    rom[0xffac] = 0x40; rom[0xffad] = (byte)page;
                    rom.Call(0x765e, bank: 8, objectPage: page);
                    partner.AdvanceFrame();
                    FailIf(rom[0xd019] != page, "Native Din dance transition must install the allocated page.");
                    rom[0xffac] = 0; rom[0xffad] = 0xd0;
                }
                if (!dance)
                {
                    // warpTransitionB's source landing calls setLinkIDOverride
                    // and selects subtype2 without rewriting initialized flags.
                    s.Link.InitializeNativeLinkCollisionProperties();
                    s.Link.PublishNativeLinkVisibility(0xc1);
                    rom[0xd000] = 3;
                    rom.Call(0x41b5, bank: 5, objectPage: 0xd0);
                    rom.Call(0x1dfa, bank: 0, objectPage: 0xd0);
                    rom.Call(0x2a16, bank: 0, accumulator: SpecialObjectId.LinkCutscene, objectPage: 0xd0);
                    rom[0xd002] = 2;
                }
                s.Link.SetScriptedPosition(new(0x48, 0x48));
                opening.Begin(dance, partner);
                FailIf(!s.Link.NativeSeasonsOpeningHandoffPending, "Original opening Link request must remain pending until dispatch.");
                {
                    var pending = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["special"][0];
                    foreach (var (field, offset) in new (string, int)[] { ("id",1), ("subid",2), ("state",4), ("visible_flags",0x1a), ("oam_flags",0x1c) })
                        FailIf(!pending.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[0xd000 + offset],
                            $"Pending normal Link dance handoff: retained actual {field} {value}/{rom[0xd000 + offset]}.");
                }
                rom[0xd000] = 3;
                rom[0xd001] = SpecialObjectId.LinkCutscene;
                rom[0xd002] = (byte)(dance ? 1 : 2);
                rom[0xcfd0] = (byte)s.Signal(0);
                // The native wake animation has 246 updates before its $ff
                // parameter; allow the succeeding gravity arc to land as well.
                for (int visit = 0; visit < (dance ? 6 : 320); visit++)
                {
                    if (visit == 2) { s.Signal(0, dance ? 0 : 1); rom[0xcfd0] = (byte)s.Signal(0); }
                    rom.Call(dance ? 0x6f11 : 0x7109, bank: 6);
                    opening.AdvanceFrame();
                    var slot = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["special"][0];
                    foreach (var (field, offset) in new (string, int)[] { ("id",1), ("subid",2), ("state",4), ("substate",5), ("visible_flags",0x1a), ("oam_flags",0x1c), ("oam_flags_backup",0x1b) })
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[0xd000+offset],
                            $"Opening Link {dance}/{visit}: actual {field} publication differs.");
                    if (dance)
                        FailIf(!slot.fields.TryGetValue("related_obj2_page", out var related) || Convert.ToInt32(related) != rom[0xd019],
                            $"Opening Link dance {visit}: actual allocated partner page differs.");
                    if (dance && rom[0xd005] == 1 || !dance && rom[0xd005] == 2)
                        FailIf(!slot.fields.TryGetValue("counter1", out var counter) || Convert.ToInt32(counter) != rom[0xd006],
                            $"Opening Link {visit}: actual cutscene countdown differs.");
                    else
                        FailIf(slot.fields.ContainsKey("counter1"), "Opening Link must not publish the unused wait counter.");
                    if (!dance && rom[0xd005] == 1)
                        FailIf(!slot.fields.TryGetValue("speed_z", out var speedZ) ||
                            Convert.ToInt32(speedZ) != unchecked((short)rom.Word(0xd014)) ||
                            Convert.ToInt32(slot.fields["z_fixed"]) != unchecked((short)rom.Word(0xd00e)),
                            $"Opening Link wake {visit}: actual vertical motion differs.");
                    else
                        FailIf(slot.fields.ContainsKey("speed_z"), "Opening Link must not publish stale vertical motion.");
                    if (!dance && rom[0xd005] == 2) break;
                }
                if (dance)
                {
                    foreach (int previousState in new[] { 12, 17, 19 })
                    {
                        // Exercise the real transition that writes the native
                        // movement registers, then the moving visit that reads them.
                        F1Set(opening, "_state", previousState);
                        F1Set(opening, "_counter", 1);
                        rom[0xd005] = (byte)previousState; rom[0xd006] = 1;
                        s.Link.SetScriptedPosition(new(0x48, 0x48));
                        rom.Word(0xd00c, 0x4800); rom.Word(0xd00a, 0x4800);
                        rom.Call(0x6f11, bank: 6);
                        opening.AdvanceFrame();
                        var motion = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["special"][0];
                        FailIf(motion.fields["angle"] is not int angle || angle != rom[0xd009] ||
                            motion.fields["speed"] is not int speed || speed != rom[0xd010] || opening.State != rom[0xd005],
                            $"Opening Link dance {previousState}: source planar register handoff differs.");
                        rom.Call(0x6f11, bank: 6);
                        opening.AdvanceFrame();
                        FailIf(s.Link.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256,
                            $"Opening Link dance {previousState}: actual movement from published registers differs.");
                        // The source doesn't reset the last velocity when
                        // leaving the three moving phases. Run the succeeding
                        // original wait/jitter/terminal dispatch with those
                        // same physical bytes, rather than normal Link state.
                        int retained = previousState switch { 12 => 14, 17 => 19, _ => 21 };
                        F1Set(opening, "_state", retained); F1Set(opening, "_counter", 2);
                        rom[0xd005] = (byte)retained; rom[0xd006] = 2;
                        // Jitter's random draw changes only the X byte.
                        rom.Call(0x6f11, bank: 6);
                        opening.AdvanceFrame();
                        var waiting = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["special"][0];
                        FailIf(!waiting.fields.TryGetValue("angle", out var retainedAngle) || Convert.ToInt32(retainedAngle) != rom[0xd009] ||
                            !waiting.fields.TryGetValue("speed", out var retainedSpeed) || Convert.ToInt32(retainedSpeed) != rom[0xd010],
                            $"Opening Link dance retained substate {retained}: last source motion must remain published.");
                    }
                }
                if (!dance) FailIf(rom[0xd005] != 2, "Native wake jump did not land within the fixture.");
                opening.End();
                if (partner is not null) s.Entities.RetireEntity(partner);
            }
        });
}
