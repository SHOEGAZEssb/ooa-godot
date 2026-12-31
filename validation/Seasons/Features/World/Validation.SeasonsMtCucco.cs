namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMtCuccoRom()
    {
        int fixture = 0;
        foreach (var (essences, flags, permanent, banana, shield) in new (byte, byte, bool, bool, byte)[] {
            (7, 0, false, true, 0), (7, 0, false, false, 0), (7, 0x20, true, true, 0),
            (7, 0x40, false, true, 0), (15, 0x80, false, false, 0), (15, 0x20, true, false, 2),
            (15, 0xc0, false, false, 3) })
        foreach (bool batched in RomHostSchedules(fixture++))
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.AssignAnimalCompanion(permanent ? 0x0d : 0x0b);
                s.Save.WriteField("wEssencesObtained", essences);
                s.Save.WriteField("wMooshState", flags);
                s.Save.WriteField("wShieldLevel", shield);
                if (banana) s.Inventory.GiveTreasure(0x47, 0);
                var reference = s.Save.Copy();
                var start = new Vector2(essences == 15 ? 0x38 : 0x40, 0x4a);
                s.Link.WarpTo(start);
                s.LoadRoom(0x2f, 0);
                s.Link.Face(Vector2I.Down);
                var rom = new BraceletRom(s.Room, start, 2, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(reference);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(0x699b);
                var slots = s.Entities.InteractionSlots;
                FailIf(slots.Resolve(2) is not MtCuccoBusinessScrub ||
                    slots.Resolve(3) is not CompanionPresetSpawnerRoomEntity { SubId: 5 } ||
                    slots.Resolve(4) is not SeasonsCompanionInteraction { Npc.Record.SubId: 6 } ||
                    rom[0xd241] != 0xce || rom[0xd341] != 0x5f || rom[0xd441] != 0x71,
                    "0:2f must reserve the three placed interactions in source order before their first visit.");

                int tick = 0;
                bool sawBanana = false;
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"0:2f flags ${flags:x2} banana {banana} update {tick} {field} ${actual:x} ROM ${expected:x}.");
                void Step(int count = 1, bool press = false)
                {
                    string[] buttons = press ? ["attack"] : [];
                    app.Step(count, Vector2.Zero, buttons, buttons, batched, () =>
                    {
                        rom.UpdateLinkItems(++tick, press ? 1 : 0, interactions: true);
                        Compare("Moosh flags", s.Save.ReadField("wMooshState"), rom.ReadNativeByte(0xc645));
                        Compare("banana", s.Save.HasTreasure(0x47) ? 1 : 0, rom.ReadNativeByte(0xc69a) >> 7);
                        Compare("disabled", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                        Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                        Compare("Link object", s.Memory.ReadField("wLinkObjectIndex"), rom.ReadNativeByte(0xcc48));
                        Compare("Link X", (int)s.Link.Position.X, rom[0xd00d]);
                        Compare("Link Y", (int)s.Link.Position.Y, rom[0xd00b]);
                        Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                            rom.ReadNativeByte(0xcba0) == 0 ? 0 : rom.Word(0xcba2) - 0x400);
                        foreach (int address in new[] { 0xd100, 0xd101, 0xd103, 0xd104, 0xd108, 0xd10b, 0xd10d, 0xd13d, 0xd13f })
                            Compare($"${address:x4}", s.Memory.ReadWramByte(address), rom[address]);
                        Compare("scrub", slots.Resolve(2) is MtCuccoBusinessScrub { Finished: false } ? 1 : 0, rom[0xd240] == 0 ? 0 : 1);
                        Compare("spawner", slots.Resolve(3) is CompanionPresetSpawnerRoomEntity ? 1 : 0, rom[0xd340] == 0 ? 0 : 1);
                        Compare("bush", slots.Resolve(5) is BusinessScrubBushRoomEntity ? 1 : 0, rom[0xd540] == 0 ? 0 : 1);
                        var terrain = s.Room.GetTerrainInfo(new(0x38, 0x58));
                        Compare("tile", terrain.Tile, rom[0xcf53]);
                        Compare("collision", terrain.Collision, rom[0xce53]);
                        var actor = slots.Resolve(4) as SeasonsCompanionInteraction;
                        Compare("controller", actor is { Finished: false } ? 1 : 0, rom[0xd440] == 0 ? 0 : 1);
                        if (actor is not { Finished: false }) return;
                        foreach (int offset in new[] { 0x42, 0x44, 0x46, 0x49, 0x4a, 0x4b, 0x4c, 0x4d, 0x4e, 0x4f,
                            0x50, 0x54, 0x55, 0x5a, 0x78, 0x7a, 0x7b })
                            Compare($"$d4{offset:x2}", actor.ReadByte(offset), rom[0xd400 + offset]);
                        Compare("banana sprite", actor.Npc.Visible ? 1 : 0, rom[0xd45a] >> 7);
                        if (!actor.Npc.Visible) return;
                        Compare("height", (int)actor.Npc.ScriptDrawOffset.Y, unchecked((sbyte)rom[0xd44f]));
                        if (sawBanana) return;
                        var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x71);
                        var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation")[actor.Npc.CurrentAnimationFrame];
                        CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, 0xd440, "$71:$06 banana", tileBase);
                        sawBanana = true;
                    });
                }
                void Show(int text)
                {
                    for (int i = 0; i < 120 && !s.Dialogue.IsOpen; i++) Step();
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text,
                        $"0:2f expected TX_{text:x4} at {tick}, got {s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}.");
                }
                void Close()
                {
                    // the gameplay ROM fixture excludes the textbox driver. Supply its close boundary to both.
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                }
                Step(6);
                Compare("mount Y", s.Save.ReadField("wLastAnimalMountPointY"), rom.ReadNativeByte(0xc638));
                Compare("mount X", s.Save.ReadField("wLastAnimalMountPointX"), rom.ReadNativeByte(0xc639));
                if (essences == 15)
                {
                    var scrub = s.Entities.EntityAdapters<BusinessScrubRoomEntity>().Single();
                    Compare("shield offer", scrub.Offer.EffectiveSubId, rom[0xd242]);
                    Compare("price", s.Memory.ReadField("wTextNumberSubstitution") |
                        s.Memory.ReadField("wTextNumberSubstitution", 1) << 8, rom.Word(0xcba8));
                    var (graphics, tileBase) = LoadSeasonsNpcGraphics(0xce);
                    var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(scrub.Npc, "_scriptAnimation")[scrub.Npc.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, 0xd240, "$ce:$06 shield merchant", tileBase);
                    Step(press: true);
                    Show(0x4502);
                    continue;
                }
                if (flags == 0x40) continue;
                Step(press: true);
                Show(banana ? 0x2211 : 0x2210);
                Close();
                if (!banana)
                {
                    Step(4);
                    Step(press: true);
                    Show(0x2210);
                    Close();
                    Step(3);
                    continue;
                }
                Show(permanent ? 0x2219 : 0x2216);
                Close();
                if (!permanent) { Show(0x2212); Close(); }
                Step(65);
                FailIf(!sawBanana || !s.Link.CompanionRideActive || s.Save.HasTreasure(0x47) ||
                    s.Memory.ReadField("wMenuDisabled") != 0 || rom[0xd440] != 0,
                    "Feeding Moosh must consume the banana, finish the mount and release the menu.");

                // re-enter after D4 with Moosh still active. Neither the merchant nor the departure bit is eligible.
                s.Save.WriteField("wEssencesObtained", 15);
                rom.SetNativeByte(0xc6bb, 15);
                s.LoadRoom(0x2f, 0);
                rom.ParseObjectAddress(0x699b);
                Step(2);
                FailIf(rom[0xd240] != 0 || rom.ReadNativeByte(0xc645) != 0x80, "Mounted Moosh must suppress the merchant.");
            }
            finally { root.Free(); }
        }

        foreach (byte essences in new byte[] { 7, 15 })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.AssignAnimalCompanion(0x0b);
                s.Save.WriteField("wEssencesObtained", essences);
                s.Save.WriteField("wMooshState", (byte)(essences == 15 ? 0x80 : 0));
                var edge = new Vector2(154, 56);
                s.LoadRoom(0x2e, 0);
                s.Link.WarpTo(edge);
                s.Link.Face(Vector2I.Right);
                var rom = new BraceletRom(s.Room, edge, 1, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(0x6991);
                rom.AdvanceInteractions(1);
                app.Step(1, Vector2.Right);
                FailIf(!s.Scrolling || s.Room.Id != 0x2f, $"Mt. Cucco east crossing failed at {s.Link.Position}.");
                // keep both waterfall guards in $d2/$d3. Stage the destination scroll in the object fixture.
                rom.BeginScroll();
                rom.CopyRoom(s.Room);
                rom[0xcc30] = 0x2f;
                rom.ParseObjectAddress(0x699b);
                var slots = s.Entities.InteractionSlots;
                FailIf(slots.Resolve(2) is not SeasonsWaterfallWarpRoomEntity || slots.Resolve(3) is not SeasonsWaterfallWarpRoomEntity ||
                    slots.Resolve(4) is not MtCuccoBusinessScrub { NativeInitializationPending: true } ||
                    rom[0xd441] != 0xce || rom[0xd541] != 0x5f || rom[0xd641] != 0x71,
                    "Mt. Cucco must retain the outgoing slots until scroll cleanup.");
                void CompareEntry()
                {
                    rom.AdvanceInteractions(s.FrameCounter);
                    FailIf((slots.Resolve(4) is MtCuccoBusinessScrub { Npc.Visible: true }) != (rom[0xd440] != 0) ||
                        (slots.Resolve(7) is BusinessScrubBushRoomEntity) != (rom[0xd740] != 0) ||
                        (slots.Resolve(6) is SeasonsCompanionInteraction) != (rom[0xd640] != 0) ||
                        s.Save.ReadField("wMooshState") != rom.ReadNativeByte(0xc645) ||
                        s.Memory.ReadWramByte(0xd101) != rom[0xd101],
                        $"Mt. Cucco scroll entry for essences ${essences:x2} differs on frame {s.FrameCounter}.");
                }
                app.Step(1, Vector2.Zero);
                CompareEntry();
                if (slots.Resolve(4) is MtCuccoBusinessScrub merchant && slots.Resolve(7) is BusinessScrubBushRoomEntity)
                {
                    var bush = merchant.BushSlot!.Bush;
                    Vector2 nativeRelativePosition = new(rom[0xd74d] - rom[0xd44d], rom[0xd74b] - rom[0xd44b]);
                    FailIf(bush.Position != merchant.Npc.Position + nativeRelativePosition || bush.TransitionDrawOffset != merchant.Npc.TransitionDrawOffset,
                        "The native bush state0 must start aligned with its related merchant during scroll initialization.");
                }
                for (int i = 0; i < 160 && s.Scrolling; i++) app.Step(1, Vector2.Zero);
                rom.FinishScroll();
                rom[0xcd00] = 1;
                FailIf(s.Scrolling || slots.Resolve(2) != null || slots.Resolve(3) != null,
                    "Mt. Cucco scroll must release both outgoing guards.");
                app.Step(1, Vector2.Zero);
                CompareEntry();
            }
            finally { root.Free(); }
        }
        CheckRejectedScrubSlotReuse();
    }

    private void CheckRejectedScrubSlotReuse()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.AssignAnimalCompanion(0x0b);
            session.Save.WriteField("wEssencesObtained", 7);
            session.Save.WriteField("wMooshState", 0);
            var reference = session.Save.Copy();
            var start = new Vector2(0x40, 0x4a);
            session.Link.WarpTo(start);
            session.LoadRoom(0x2f, 0);
            session.Link.Face(Vector2I.Down);
            var rom = new BraceletRom(session.Room, start, 2, 0xff, game: OracleGame.Seasons);
            rom.LoadSave(reference);
            rom.InitializeWalkingAnimation();
            rom.SetNativeByte(0xcd00, 1);
            rom.ParseObjectAddress(0x699b);
            var slots = session.Entities.InteractionSlots;
            var old = (MtCuccoBusinessScrub)slots.Resolve(2)!;
            MtCuccoBusinessScrub? successor = null;
            var probe = new PartMovementScratchProbe(() =>
            {
                // The lower native merchant rejected on this visit. A later
                // allocator must see the cleared page before end-of-frame cleanup.
                FailIf(slots.At(2) is not null || session.Memory.ReadWramByte(0xd240) != 0,
                    "Rejected Mt. Cucco merchant must delete its physical page on its own visit.");
                // Recreate the same source identity, not merely a different id.
                // A fresh var03 distinguishes this allocation from the retired one.
                var actor = NpcCharacter.CreateFromRecord(old.Npc.BaseRecord, session.Room.AssetRoot);
                SeasonsNpcPresentation.ApplySpritePalettes(actor, session.World.SpritePalettes);
                successor = session.Entities.TryAllocateInteraction(() => new MtCuccoBusinessScrub(actor,
                    new BusinessScrubDatabase(session.Room.AssetRoot), session.Room, session));
                FailIf(successor is null || slots.RequireIndex(successor) != 2,
                    "The later allocator must reuse the lower deleted INTERACTION page.");
                session.Memory.SetWramByte(0xd243, 0x5a);
            }, NativeObjectPool.Interaction);
            slots.Bind(probe, 15);
            session.Entities.AddEntity(probe);
            app.Step(1, Vector2.Zero);
            rom.UpdateLinkItems(1, 0, interactions: true);
            FailIf(rom[0xd240] != 0, "The original rejected merchant must execute interactionDelete.");
            int at = rom.AllocateInteraction();
            rom[at + 1] = 0xce;
            rom[at + 2] = MtCuccoBusinessScrub.Shield;
            rom[at + 3] = 0x5a;
            FailIf(at != 0xd240 || successor is null || slots.Resolve(2) != successor ||
                Enumerable.Range(0, 4).Any(offset => session.Memory.ReadWramByte(at + offset) != rom[at + offset]),
                "Deferred old cleanup must not erase a fresh same-type, same-subtype native allocation.");
            session.Entities.RetireEntity(probe);
            GD.Print("Validated rejected Mt. Cucco source deletion, same-pass interaction reuse and deferred cleanup against original-ROM allocation.");
        }
        finally { root.Free(); }
    }
}
