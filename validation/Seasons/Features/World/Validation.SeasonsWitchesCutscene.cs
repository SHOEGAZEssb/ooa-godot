namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsFirstWitchCutscene()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.Witches1Seen, false);
            s.Memory.SetField("wIsLinkedGame", 0);
            s.DebugTravel(0, 0);
            s.Link.WarpTo(new(120, 88));
            var slot = s.Entities.InteractionSlots.OccupiedSlots().Single(x => x.Entity is SeasonsWitchesCutscene);
            int at = 0xd040 + slot.Index * 256;
            var native = new BraceletRom(s.Room, s.Link.Position, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native[0xcc49] = 0; native[0xcc4c] = 0; native[0xcd00] = 1;
            native.ParseObjectAddress(0x6ba3);
            // The first interaction exists even with a non-linked save. The
            // real room-stream parse also allocates the remote Maku controller.
            FailIf(native[at + 1] != 0xb3 || native[at + 2] != 0,
                $"Native first witch cutscene was not allocated at {at:x4}.");
            bool firstText = false;
            for (int tick = 0; tick < 160 && !firstText; tick++)
            {
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceParts();
                native.AdvanceInteractions(s.FrameCounter);
                native.AdvancePaletteThread();
                FailIf(s.Memory.ReadWramByte(at + 4) != native[at + 4] ||
                    s.Memory.ReadField("wMenuDisabled") != native.ReadNativeByte(s.Memory.FieldAddress("wMenuDisabled")) ||
                    s.DisabledObjects != native.ReadNativeByte(s.Memory.FieldAddress("wDisabledObjects")) ||
                    s.Memory.ReadWramByte(at + 0x0b) != native[at+0x0b] ||
                    s.Memory.ReadWramByte(at + 0x0d) != native[at+0x0d],
                    $"First witch cutscene update {tick}: state {s.Memory.ReadWramByte(at+4)}/{native[at+4]}, mask {s.DisabledObjects:x2}/{native.ReadNativeByte(s.Memory.FieldAddress("wDisabledObjects")):x2}, position {s.Memory.ReadWramByte(at+0x0d)}/{native[at+0x0d]}.");
                if (s.Dialogue.IsOpen)
                {
                    FailIf(s.Dialogue.SourceTextId != 0x5000 || native[0xcba0] == 0,
                        "First witch must open the original TX_5000 at the native palette boundary.");
                    firstText = true;
                    s.Dialogue.Close();
                }
            }
            FailIf(!firstText, "First witch did not reach the native initial dialogue.");
            var textSeen = new HashSet<int>();
            for (int tick = 0; tick < 800 && !s.Save.HasGlobalFlag(SeasonsGlobalFlag.Witches1Seen); tick++)
            {
                app.Step(1, Vector2.Zero, batched: batched);
                if (s.Dialogue.IsOpen)
                {
                    if (s.Dialogue.SourceTextId is int text) textSeen.Add(text);
                    s.Dialogue.Close();
                }
            }
            FailIf(!textSeen.Contains(0x5001) || !s.Save.HasGlobalFlag(SeasonsGlobalFlag.Witches1Seen) ||
                s.DisabledObjects != 0 || s.Entities.Entities<CloakedWitch>().Count != 0,
                "The first visitor must complete TX_5001, retire and release input.");
        });
    }
}
