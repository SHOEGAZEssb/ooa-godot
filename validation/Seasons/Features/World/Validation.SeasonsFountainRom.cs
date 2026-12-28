namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsFountainRom()
    {
        const int room = 0xe7, fairyFlag = 0x65, lady = 0xd340, frameCounter = 0xcc00;
        const int textActive = 0xcba0, choiceResult = 0xcba5, secretBuffer = 0xd478;
        const int scrollMode = 0xcd00, scrolling = 8, fountainCycle = 48;
        const int fairyFlags = 0xc6d6, fairyMask = 0x20, shortSecretIndex = 0xc6e6;
        const int layerBase = 4, layerSpray = 5, maxWait = 30;
        const int palette = 6, dirtySprites = 0xffa5, sprayShade = 3;
        const int yes = 0, no = 1;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var symbols = new LinkedGameNpcDatabase(SeasonsGameContent.AssetRoot).SecretSymbols;
            s.Save.WriteField("wGameID", 0x34);
            s.Save.WriteField("wGameID", 0x12, 1);
            foreach (var (linked, key, begun) in new[] { (false, true, false), (true, false, false),
                (true, true, false), (true, true, true) })
            {
                byte linkedByte = (byte)(linked ? 1 : 0);
                s.Memory.SetField("wIsLinkedGame", linkedByte);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.GnarledKeyGiven, key);
                FailIf(s.Save.HasGlobalFlag(fairyFlag) != begun, "Fairy secret flag did not persist across visits.");
                bool walkIn = !linked;
                if (walkIn)
                {
                    // Keep the outgoing slots empty so the incoming stream starts at slot two.
                    s.LoadRoom(0xe6, 0, spawn: false);
                    var edge = Enumerable.Range(1, 6).Select(row => new Vector2(154, row * 16 + 8))
                        .First(point => !s.Link.World.Collides(point) && s.Link.World.GetActiveTerrain(point).Terrain.Hazard == HazardType.None);
                    s.Link.WarpTo(edge);
                    s.Link.Face(Vector2I.Right);
                    app.Step(1, Vector2.Right);
                    FailIf(!s.Transitions.ScrollActive || s.Room.Id != room, $"Expected $0:$e6 -> $0:$e7 from {edge}.");
                }
                else
                {
                    s.LoadRoom(room, 0);
                    s.Link.WarpTo(new(104, 70));
                    s.Link.Face(Vector2I.Up);
                }
                var rom = new DialogueRom(s.Save);
                rom[0xcc01] = linkedByte;
                rom[0xcc49] = 0;
                rom[0xcc4c] = room;
                rom[0xd00d] = (byte)s.Link.Position.X;
                rom[0xd00b] = (byte)s.Link.Position.Y;
                rom[frameCounter] = s.Save.ReadField("wPlaytimeCounter");
                rom.AddNpc(2, 0x3d, 0x80, 80, 88);
                rom.AddNpc(3, 0xd8, 0, 104, 56);
                rom.AddNpc(layerBase, 0x4c, 7, 80, 62);
                rom.AddNpc(layerSpray, 0x4c, 8, 80, 56);
                int tick = 0;
                void Step(bool talk = false)
                {
                    tick++;
                    string[] keys = talk ? ["attack"] : [];
                    app.StepLogicalUpdates(1, Vector2.Zero, keys, keys);
                    int? opened = rom.AdvanceTalkInteractions(talk ? 1 : 0, talk);
                    string at = $"Seasons $0:$e7 linked={linked}, key={key}, begun={begun}, update {tick}";
                    // $4c:$07 runs loadPaletteHeader($9b) on the first interaction pass.
                    if (tick == 1)
                        FailIf((rom[dirtySprites] & (1 << palette)) == 0, $"{at} ROM did not publish OBJ palette 6.");
                    for (int shade = 0; shade < 4; shade++)
                    {
                        Color expected = rom.SpritePaletteColor(palette, shade);
                        Color actual = s.World.SpritePalettes[palette, shade];
                        FailIf(actual != expected, $"{at} OBJ palette 6 shade {shade} {actual}/{expected}.");
                    }
                    for (int slot = layerBase; slot <= layerSpray; slot++)
                    {
                        int addr = 0xd000 + slot * 0x100;
                        var layer = s.Entities.InteractionSlots.Resolve(slot) as SeasonsStaticDecoration
                            ?? throw new InvalidOperationException($"{at} missing fountain slot {slot}.");
                        var npc = layer.Npc;
                        int visible = rom[addr + 0x5a];
                        // The spray uses only shade 3. Check both actors' composed textures
                        // because each captured its own palette before the header was loaded.
                        FailIf(npc.Record.Palette != palette || (rom[addr + 0x5c] & 7) != palette,
                            $"{at} $4c:${npc.Record.SubId:x2} expected OBJ palette 6.");
                        if (tick == 1 || walkIn && s.Transitions.ScrollActive)
                            for (int shade = slot == layerBase ? 1 : sprayShade; shade < 4; shade++)
                                FailIf(!npc.CurrentAnimationUsesColor(rom.SpritePaletteColor(palette, shade)),
                                    $"{at} $4c:${npc.Record.SubId:x2} missing OBJ palette 6 shade {shade}.");
                        FailIf(layer.ReadByte(0x40) != rom[addr + 0x40] || npc.Record.SubId != rom[addr + 0x42] ||
                            npc.Position != new Vector2(rom[addr + 0x4d], rom[addr + 0x4b]) ||
                            layer.ReadByte(0x5a) != visible || npc.Visible != ((visible & 0x80) != 0) ||
                            npc.ZIndex != ObjectDrawPriority.FromVisible(visible) ||
                            npc.CurrentAnimationCounter != rom[addr + 0x60],
                            $"{at} $4c:${npc.Record.SubId:x2} visible ${layer.ReadByte(0x5a):x2}/${visible:x2}, " +
                            $"counter {npc.CurrentAnimationCounter}/{rom[addr + 0x60]}, frame {s.FrameCounter}/{rom[frameCounter]}.");
                    }
                    var actor = s.Entities.InteractionSlots.Resolve(3) as SeasonsTalkNpcRoomEntity;
                    FailIf((actor != null) != (rom[lady] != 0) || (actor != null) != (linked && key),
                        $"{at} $d8:$00 presence {actor != null}/{rom[lady] != 0}.");
                    if (actor == null) return;
                    FailIf(actor.ReadByte(0x7e) != rom[lady + 0x3e] || actor.ReadByte(0x7f) != rom[lady + 0x3f] ||
                        actor.Npc.TextId != rom.Word(lady + 0x32) || actor.Script!.Counter != rom[lady + 6] ||
                        actor.Npc.Visible != ((rom[lady + 0x1a] & 0x80) != 0) ||
                        actor.Npc.CurrentAnimationCounter != rom[lady + 0x20] ||
                        s.Save.HasGlobalFlag(fairyFlag) != ((rom[fairyFlags] & fairyMask) != 0) ||
                        s.Save.ReadField("wShortSecretIndex") != rom[shortSecretIndex] ||
                        s.Dialogue.IsOpen != rom.Active || opened.HasValue && s.Dialogue.SourceTextId != opened,
                        $"{at} $d8:$00 loaded {actor.Npc.TextId:x4}/{rom.Word(lady + 0x32):x4}, " +
                        $"animation {actor.Npc.CurrentAnimationCounter}/{rom[lady + 0x20]}, wait {actor.Script!.Counter}/{rom[lady + 6]}, " +
                        $"dialogue {s.Dialogue.IsOpen}/{rom.Active} TX_{s.Dialogue.SourceTextId:x4}/{opened:x4}.");
                }

                void Expect(int text, int? choice = null, bool talk = false)
                {
                    Step(talk);
                    for (int wait = 0; wait < maxWait && !rom.Active; wait++) Step();
                    FailIf(!rom.Active || s.Dialogue.SourceTextId != text, $"Fountain expected TX_{text:x4}, got TX_{s.Dialogue.SourceTextId:x4}.");
                    if (text == 0x5308)
                    {
                        string secret = string.Concat(Enumerable.Range(0, 5).Select(i => symbols[rom.Text(secretBuffer + i)]));
                        FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(secret)),
                            $"TX_5308 missing ROM Fairy secret '{secret}'.");
                    }
                    // Finish each prompt at the same object boundary, preserving the native wait and branch.
                    Step();
                    if (choice.HasValue) s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    else s.Dialogue.Close();
                    rom[textActive] = 0;
                    rom[choiceResult] = (byte)(choice ?? 0xff);
                    rom.AdvanceText(0, 0);
                }

                if (walkIn)
                {
                    rom[scrollMode] = scrolling;
                    int duration = s.Transitions.ScrollTotalFrames;
                    for (int i = 0; i < duration; i++) Step();
                    FailIf(s.Transitions.ScrollActive, "Fountain scroll remained active after arrival.");
                    rom[scrollMode] = 1;
                }
                for (int i = 0; i < fountainCycle; i++) Step();
                if (!linked || !key) continue;
                if (!begun)
                {
                    Expect(0x5306, no, talk: true);
                    Expect(0x530a);
                    Step();
                    Expect(0x5306, yes, talk: true);
                    Expect(0x5307, no);
                }
                Expect(0x530b, yes, talk: begun);
                Expect(0x5308, no);
                Expect(0x5308, yes);
                Expect(0x5309);
                Step();
                FailIf(!s.Save.HasGlobalFlag(fairyFlag) || s.Entities.InteractionSlots.Resolve(3) is not
                    SeasonsTalkNpcRoomEntity { Script.InputDisabled: false }, "Fairy secret did not finish and restore control.");
            }
        }
        finally { root.Free(); }
    }
}
