namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTempleLayersRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            s.Entities.Clear();
            var screen = s.StartOpening(SeasonsOpeningPhase.TempleSinking).Screen;
            // The original scene replacement separately saves/restores
            // wGfxRegs1; the logical camera is not part of that snapshot.
            screen.SetRegisters(0x0e);
            screen.ScrollY = 2; screen.ScrollX = 0;
            screen.WindowY = 0x66; screen.WindowX = 0x4c - 7;
            var saved = screen.CaptureRegisters();
            var registers = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
            registers[0xc485] = s.OpeningData.Registers(0x0e)[0];
            registers[0xc486] = 2; registers[0xc487] = 0;
            registers[0xc488] = 0x66; registers[0xc489] = 0x4c;
            registers.Call(0x7a01, bank: 3);
            screen.SetRegisters(4);
            screen.CameraY = 0x21; screen.CameraX = 0x17;
            registers[0xc485] = 0; registers[0xc486] = 0xff; registers[0xc487] = 0xff;
            registers[0xc488] = 0; registers[0xc489] = 0;
            registers[0xffa8] = 0x21; registers[0xffaa] = 0x17;
            registers.Call(0x7a17, bank: 3);
            screen.RestoreRegisters(saved);
            var restored = screen.CaptureRegisters();
            FailIf(restored.Lcdc != registers[0xc485] || restored.ScrollY != registers[0xc486] ||
                restored.ScrollX != registers[0xc487] || restored.WindowY != registers[0xc488] ||
                restored.WindowX + 7 != registers[0xc489] ||
                screen.CameraY != registers[0xffa8] || screen.CameraX != registers[0xffaa],
                "Temple scene return must restore the actual hardware display registers, not the logical camera.");
            var rom = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing,
                game: OracleGame.Seasons);
            var actors = new List<(SeasonsOpeningActor Actor, int Page, int Index)>();
            foreach (int subid in new[] { 1, 0 })
            {
                var actor = s.Entities.TryAllocateInteraction(() =>
                    new SeasonsOpeningActor(s, 0x77, subid, Vector2.Zero, 0))!;
                int index = s.Entities.InteractionSlots.RequireIndex(actor);
                int page = rom.AllocateInteraction();
                rom.SetNativeByte(page + 1, 0x77);
                rom.SetNativeByte(page + 2, (byte)subid);
                FailIf(page != 0xd040 + index * 256, "Temple layer physical allocation differs.");
                actors.Add((actor, page, index));
            }
            foreach (var (scy, scx, wy, wx, signal) in new (int, int, int, int, int)[]
                { (0,0,0,0x4c,0), (12,4,0x20,0x4c,0), (13,3,0x21,0x4b,0), (255,240,255,1,0x80), (255,240,255,1,0) })
            {
                // Both games receive independent hardware-style register
                // inputs; the Godot window origin excludes Game Boy WX's 7.
                screen.ScrollY = scy; screen.ScrollX = scx;
                screen.WindowY = wy; screen.WindowX = wx - 7;
                s.Signal(3, signal);
                rom.SetNativeByte(0xc486, (byte)scy);
                rom.SetNativeByte(0xc487, (byte)scx);
                rom.SetNativeByte(0xc488, (byte)wy);
                rom.SetNativeByte(0xc489, (byte)wx);
                rom.SetNativeByte(0xcfd3, (byte)signal);
                foreach (var (actor, _, _) in actors) actor.AdvanceFrame();
                rom.AdvanceInteractions(s.FrameCounter);
                var captured = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"];
                foreach (var (actor, page, index) in actors)
                {
                    var slot = captured[index];
                    bool visible = (rom.ReadNativeByte(page + 0x1a) & 0x80) != 0;
                    FailIf(slot.occupied != true || Convert.ToInt32(slot.fields["enabled"]) != rom.ReadNativeByte(page) ||
                        Convert.ToInt32(slot.fields["state"]) != rom.ReadNativeByte(page + 4) ||
                        (bool)slot.fields["visible"] != visible ||
                        Convert.ToInt32(slot.fields["visible_flags"]) != rom.ReadNativeByte(page + 0x1a),
                        $"Temple layer {actor.Subid} lifecycle/visibility differs.");
                    FailIf(!slot.fields.TryGetValue("oam_tile_base", out var tileBase) ||
                        Convert.ToInt32(tileBase) != rom.ReadNativeByte(page + 0x1d),
                        $"Temple layer {actor.Subid} actual common-sprite tile selection differs.");
                    FailIf(visible && (Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(page + 12) ||
                        Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(page + 10)),
                        $"Temple layer {actor.Subid} actual scroll/window coordinates differ.");
                }
            }
        });
}
