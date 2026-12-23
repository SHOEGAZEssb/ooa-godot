namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsNorthHoronRickyRom()
    {
        foreach (var (essences, flags, permanent, linked) in new (int, int, bool, bool)[] {
            (1, 0, true, false), (2, 0x40, true, false), (2, 0x80, true, false),
            (2, 0xc0, false, false), (2, 0x80, false, false), (2, 0x20, false, false),
            (2, 0, true, false), (2, 0, true, true), (2, 0, false, true) })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.AssignAnimalCompanion(permanent ? SpecialObjectId.Ricky : SpecialObjectId.Moosh);
                s.Save.WriteField("wEssencesObtained", (byte)essences);
                s.Save.WriteField("wRickyState", (byte)flags);
                bool otherFlute = !permanent && flags == 0x20;
                if (otherFlute) s.Save.WriteField("wFluteIcon", SpecialObjectId.Moosh - 0x0a);
                s.DebugTravel(0, 0x64);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.Link.WarpTo(new(80, 16));
                var approach = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
                approach.LoadSave(s.Save);
                approach.SetNativeByte(0xc643, (byte)flags);
                approach[0xd140] = 1; approach[0xd141] = 0x5f; approach[0xd142] = 6;
                approach.AdvanceInteractions(0);
                void WalkToRoom(Vector2 direction, int destination)
                {
                    for (int i = 0; i < 220 && !s.Transitions.IsTransitioning; i++) app.Step(1, direction);
                    app.Step(100, Vector2.Zero);
                    FailIf(s.RoomId != destination || s.Transitions.IsTransitioning,
                        $"North Horon expected room {destination:x2}, got {s.RoomId:x2} at {s.Link.Position}.");
                }
                WalkToRoom(Vector2.Up, 0x54);
                FailIf(s.Save.ReadField("wRickyState") != approach.ReadNativeByte(0xc643),
                    "The North Horon approach must retire Ricky's preset when another animal's flute is active.");
                var rom = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc01, (byte)(linked ? 1 : 0));
                // the two placed interactions, in object-list order, run through updateInteractions.
                rom[0xd140] = 1; rom[0xd141] = 0x5f; rom[0xd142] = 1;
                rom[0xd240] = 1; rom[0xd241] = 0x71; rom[0xd242] = 3;
                int tick = 0;
                void NativeStep() => rom.AdvanceInteractions(++tick);
                NativeStep();
                var controller = s.Entities.EntityAdapters<SeasonsCompanionInteraction>().SingleOrDefault(actor => !actor.Finished);
                bool placed = rom[0xd100] != 0;
                bool expected = (essences & 2) != 0 && !otherFlute && (flags & 0x40) == 0 && (!permanent || (flags & 0x80) == 0);
                FailIf(placed != expected || placed != CompanionRuntimeState.AnyActive(s.Memory) ||
                    (controller != null) != (rom[0xd240] != 0) || (controller != null) != ((flags & 0x80) == 0),
                    $"Ricky placement or conversation admission differs for essences={essences}, flags={flags:x2}, permanent={permanent}.");
                if (!placed) continue;
                foreach (int address in new[] { 0xd101, 0xd10b, 0xd10d })
                    FailIf(s.Memory.ReadWramByte(address) != rom.ReadNativeByte(address),
                        $"North Horon preset differs at ${address:x4}.");
                FailIf(s.Save.ReadField("wLastAnimalMountPointY") != rom.ReadNativeByte(0xc638) ||
                    s.Save.ReadField("wLastAnimalMountPointX") != rom.ReadNativeByte(0xc639),
                    "North Horon must remember the preset mount position.");
                if (controller == null) continue;
                FailIf(controller.Npc.CurrentAnimationCounter != rom[0xd260] ||
                    controller.Npc.CurrentAnimationParameter != rom[0xd261] ||
                    controller.Npc.Visible,
                    "Ricky's conversation controller must retain the native uninitialized graphics state until the flute grant.");

                for (int i = 0; i < 100 && s.Link.Position.Y > 68; i++) app.Step(1, Vector2.Up);
                void Talk()
                {
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    rom.Word(0xd00a, (int)(s.Link.PrecisePosition.Y * 256));
                    rom.Word(0xd00c, (int)(s.Link.PrecisePosition.X * 256));
                    rom[0xd13d] = 1; // Link's A-button contact is the input to the original interaction.
                    NativeStep();
                }
                void Show(int text)
                {
                    int portFrames = 0, romFrames = 0;
                    while (portFrames < 180 && !s.Dialogue.IsOpen) { app.Step(1, Vector2.Zero); portFrames++; }
                    while (romFrames < 180 && rom.ReadNativeByte(0xcba0) == 0) { NativeStep(); romFrames++; }
                    int romText = rom.ReadNativeByte(0xcba2) + (rom.ReadNativeByte(0xcba3) << 8) - 0x400;
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text || rom.ReadNativeByte(0xcba0) == 0 || romText != text,
                        $"Ricky expected TX_{text:x4}, port={s.Dialogue.SourceTextId:x4}, ROM={romText:x4}, Link={s.Link.Position}, command={controller.Script?.CurrentCommandIndex}.");
                    if (text != 0x2005)
                        FailIf(portFrames != romFrames, $"Ricky TX_{text:x4} opened after {portFrames} updates, ROM {romFrames}.");
                }
                void Close()
                {
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                }
                Talk(); Show(linked ? 0x200a : 0x2000); Close();
                app.Step(4, Vector2.Zero); NativeStep(); NativeStep();
                FailIf(s.Save.ReadField("wRickyState") != rom.ReadNativeByte(0xc643) || s.DisabledObjects != 0 ||
                    CompanionRuntimeState.ReadScriptButton(s.Memory) != 0, "Ricky must release Link and remember the first conversation.");
                s.Inventory.GiveTreasure(TreasureId.RickyGloves, 0);
                rom.LoadSave(s.Save);
                Talk(); Show(linked ? 0x200b : 0x2000); Close(); Show(0x2001); Close();
                Show(permanent ? linked ? 0x200c : 0x2006 : 0x2002); Close();
                var sounds = s.Sound.AttachPlayRequestAudit();
                rom.ClearSounds();
                if (permanent)
                {
                    Show(0x0038);
                    FailIf(sounds.Requests.Count(cue => cue == 0x4c) != 1 || rom.Sounds.Count(cue => cue == 0x4c) != 1,
                        "Granting Ricky's Flute must play SND_GETITEM once when TX_0038 opens.");
                    FailIf(!controller.Npc.Visible || controller.Npc.Position != new Vector2(rom[0xd24d], rom[0xd24b]) ||
                        controller.ReadByte(0x5a) != rom[0xd25a] || controller.ReadByte(0x5c) != rom[0xd25c],
                        "Ricky's Flute must appear above Link during the item-get text.");
                    if (!linked)
                    {
                        for (int i = 0; i < 180 && !s.Dialogue.IsPageComplete; i++) app.Step(1, Vector2.Zero);
                        FailIf(!s.Dialogue.IsPageComplete || !controller.Npc.Visible,
                            "The flute must stay visible while Link reads the reward.");
                        await CaptureSeasonsOpeningScreen("north-horon-ricky-flute", root.GetViewport());
                    }
                    // read TX_0038 with A through each text window. The retail
                    // interaction samples wTextIsActive before the text thread updates.
                    bool advancedPage = false;
                    for (int i = 0; i < 600 && s.Dialogue.IsOpen && s.Dialogue.SourceTextId == 0x0038; i++)
                    {
                        bool press = s.Dialogue.IsPageComplete && !s.Dialogue.IsScrollingText && i % 2 == 0;
                        advancedPage |= press && s.Dialogue.HasNextMessage;
                        NativeStep();
                        app.Step(1, Vector2.Zero, press ? ["attack"] : [], press ? ["attack"] : []);
                        FailIf(!controller.Npc.IsVisibleInTree() || (rom[0xd25a] & 0x80) == 0,
                            "Ricky's Flute disappeared before TX_0038 finished.");
                    }
                    FailIf(!advancedPage || s.Dialogue.IsOpen, "The complete flute description must advance and close with A.");
                    rom.SetNativeByte(0xcba0, 0);
                    Show(0x2008);
                    FailIf(controller.Npc.IsVisibleInTree() || (rom[0xd25a] & 0x80) != 0,
                        "Ricky must put away the flute before giving directions in TX_2008.");
                    Close();
                }
                // the independent special-object fixture covers the mount. Deliver its completion
                // to the ROM script only after it has issued its own force-mount request.
                for (int i = 0; i < 120 && rom[0xd103] != 1; i++) NativeStep();
                FailIf(rom[0xd103] != 1, "The original conversation did not request mounting Ricky.");
                rom.SetNativeByte(0xcc48, 0xd1);
                Show(0x2005);
                FailIf(sounds.Requests.Count(cue => cue == 0x4c) != (permanent ? 1 : 0) ||
                    rom.Sounds.Count(cue => cue == 0x4c) != (permanent ? 1 : 0),
                    "Only the permanent companion's flute grant plays the treasure cue.");
                FailIf(!s.Link.CompanionRideActive || s.Inventory.HasTreasure(TreasureId.RickyGloves) ||
                    s.Inventory.HasTreasure(TreasureId.Flute) != permanent || s.Inventory.FluteIcon != rom.ReadNativeByte(0xc6af) ||
                    s.Save.ReadField("wRickyState") != rom.ReadNativeByte(0xc643),
                    "Ricky's glove debit, flute, persistent state or mounted handoff differs.");
                Close(); app.Step(4, Vector2.Zero); NativeStep(); NativeStep();
                FailIf(!controller.Finished || rom[0xd240] != 0 || s.DisabledObjects != 0 || s.Memory.ReadField("wMenuDisabled") != 0,
                    "The final conversation must delete its controller and release the controls.");
                WalkToRoom(Vector2.Down, 0x64);
                FailIf(!s.Link.CompanionRideActive, "Link must ride Ricky through the ordinary return scroll.");
            }
            finally { root.Free(); }
        }
    }
}
