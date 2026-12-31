namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsOpeningMusicRom() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, _) =>
        {
            var s = root._seasonsGameplay!;
            foreach (bool visited in new[] { false, true })
            foreach (bool musicStarted in new[] { false, true })
            {
                s.Entities.Clear();
                s.Save.SetRoomFlag(0, 0x98, 0x40, visited);
                s.Signal(7, musicStarted ? 1 : 0);
                s.Sound.SetMusicVolume(3);
                var sounds = s.Sound.AttachPlayRequestAudit();
                var actor = s.Entities.TryAllocateInteraction(() =>
                    new SeasonsOpeningActor(s, 0x85, 0, Vector2.Zero, 0))!;
                int index = s.Entities.InteractionSlots.RequireIndex(actor);
                var rom = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing,
                    game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc49, 0); // getARoomFlags reads the active overworld group.
                rom.SetNativeByte(0xcfd7, (byte)(musicStarted ? 1 : 0));
                rom.SetNativeByte(0xffb4, 0x83);
                int page = rom.AllocateInteraction();
                rom.SetNativeByte(page + 1, 0x85);
                FailIf(page != 0xd040 + index * 256, "Opening music must use the actual native interaction allocation.");
                void CheckSlot()
                {
                    var slot = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][index];
                    FailIf(slot.occupied != (rom.ReadNativeByte(page) != 0),
                        "Opening music allocation lifecycle differs.");
                    if (slot.occupied != true) return;
                    foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("var37", 0x37) })
                    {
                        if (field == "var37" && !actor.Initialized) continue;
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom.ReadNativeByte(page + offset),
                            $"Opening music {field} differs: {value}/{rom.ReadNativeByte(page + offset)}.");
                    }
                }
                CheckSlot();
                // Exercise both sides of the actual $70 volume threshold,
                // the already-started early return, and visited-room deletion.
                foreach (int x in new[] { 0x6f, 0x70, 0x71, 0x6f })
                {
                    s.Link.SetScriptedPosition(new(x, 72));
                    rom.Word(0xd00c, x << 8);
                    if (actor.Finished) break;
                    actor.AdvanceFrame();
                    rom.AdvanceInteractions(s.FrameCounter);
                    CheckSlot();
                    FailIf(s.Signal(7) != rom.ReadNativeByte(0xcfd7) ||
                        s.Sound.MusicVolume != (rom.ReadNativeByte(0xffb4) & 3) ||
                        !sounds.Requests.SequenceEqual(rom.Sounds) || !actor.Finished && actor.Node.Visible,
                        "Opening music must preserve real volume, cue, signal and invisible controller behavior.");
                }
            }
        });
}
