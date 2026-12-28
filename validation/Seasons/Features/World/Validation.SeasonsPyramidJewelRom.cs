namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsPyramidJewelRom()
    {
        foreach (bool batched in BothRomHostSchedules)
        {
            ReplayPyramidJewel(batched, linked: true, flags: 0);
            ReplayPyramidJewel(batched, linked: true, flags: 0, fullPool: true);
            ReplayPyramidJewel(batched, linked: false, flags: 0);
            ReplayPyramidJewel(batched, linked: true, flags: 0x20);
            ReplayPyramidJewel(batched, linked: true, flags: 0xa0);
            ReplayPyramidJewel(batched, linked: false, flags: 0x20);
        }
    }

    private void ReplayPyramidJewel(bool batched, bool linked, byte flags, bool fullPool = false)
    {
        const int room = 0x12, group = 5, chest = 0x32, textActive = 0xcba0;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetLinkedGame(linked);
            s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
            s.Save.SetRoomFlag(group, room, (byte)(flags | 0x10));
            var reference = s.Save.Copy();
            s.LoadRoom(room, 0, group: group);
            s.Sound.SelectRoomMusic(group, room, s.Save);
            s.Sound.CheckPlayRoomMusic();
            var start = new Vector2(40, 80);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Up);
            var rom = new BraceletRom(s.Room, start, ObjectDirection.Up, -1, game: OracleGame.Seasons);
            rom.LoadSave(reference);
            rom.InitializeWalkingAnimation();
            rom.SetNativeByte(0xcc01, (byte)(linked ? 1 : 0));
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            // group5Music[$12], Seasons $04:4b5e.
            rom.SetNativeByte(0xcc62, 0x36);
            rom.SetNativeByte(0xcc51, 0x36);
            rom[0xcd00] = 1;
            rom.ParseObjectAddress(0x6d0f);
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0xe3);
            var sounds = s.Sound.AttachPlayRequestAudit();
            s.Sound.ClearPlayRequestAudit();
            rom.ClearSounds();
            int tick = 0;
            var poses = new HashSet<int>();
            string Context() => $"$5:12 linked={linked} flags=${flags:x2} full={fullPool} update {tick} batched={batched}";
            void Compare(string name, int actual, int expected) =>
                FailIf(actual != expected, $"{Context()} {name} ${actual:x}/ROM ${expected:x}.");
            void Step(int count = 1, bool press = false, Vector2 direction = default)
            {
                string[] buttons = press ? ["attack"] : [];
                app.Step(count, direction, buttons, buttons, batched, () =>
                {
                    tick++;
                    rom.UpdateLinkItems(s.FrameCounter, press ? 1 : direction == Vector2.Up ? 0x40 :
                        direction == Vector2.Down ? 0x80 : 0, interactions: true);
                    rom.AdvanceChangedTiles();
                    Compare("chest", s.Room.Layout[chest], rom[0xcf00 + chest]);
                    Compare("room flags", s.Save.GetRoomFlags(group, room), rom[0xca12]);
                    Compare("scripted chest", s.Memory.ReadField("wcca1"), rom.ReadNativeByte(0xccbb));
                    Compare("opened position", s.Memory.ReadField("wcca2"), rom.ReadNativeByte(0xccbc));
                    for (int i = 0; i < 2; i++)
                        Compare($"override {i}", s.Memory.ReadField("wChestContentsOverride", i), rom.ReadNativeByte(0xccbd + i));
                    Compare("objects", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                    Compare("music", s.Sound.NativeActiveMusic, rom.ReadNativeByte(0xcc51));
                    Compare("textbox", s.Dialogue.IsOpen ? 1 : 0, rom.ReadNativeByte(textActive) != 0 ? 1 : 0);
                    Compare("Gasha Seeds", s.Inventory.GashaSeeds, rom.ReadNativeByte(0xc6ba));
                    Compare("Pyramid Jewel", s.Inventory.HasTreasure(0x4d) ? 1 : 0, (rom.ReadNativeByte(0xc69b) >> 5) & 1);
                    for (int slot = 2; slot < ObjectSlotPool.Capacity; slot++)
                    {
                        int page = 0xd000 + slot * 256;
                        var entity = s.Entities.InteractionSlots.Resolve(slot);
                        if (entity is EnemyAiSlotReservation) continue;
                        int id = entity switch
                        {
                            SeasonsPyramidJewelHelper => 0x90, SeasonsJewelVire => 0xe3,
                            StationaryDebrisRoomEntity => 5, GroundTreasureRoomEntity => 0x60, null => 0,
                            _ => throw new InvalidOperationException($"{Context()} unexpected slot {slot} {entity.GetType().Name}.")
                        };
                        Compare($"slot {slot}", id, rom[page + 0x40] == 0 ? 0 : rom[page + 0x41]);
                        if (entity is StationaryDebrisRoomEntity puff)
                        {
                            Compare("puff X", (int)puff.Node.Position.X, rom[page + 0x4d]);
                            Compare("puff Y", (int)puff.Node.Position.Y, rom[page + 0x4b]);
                        }
                        if (id is 0x90 or 0xe3)
                            foreach (int offset in new[] { 0x42, 0x44, 0x45, 0x46, 0x4b, 0x4d, 0x4f, 0x55 })
                                Compare($"slot {slot} +${offset:x2}", s.Memory.ReadWramByte(page + offset), rom[page + offset]);
                        if (entity is SeasonsJewelVire vire && rom[page + 0x44] != 0)
                        {
                            Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                                rom.ReadNativeByte(textActive) != 0 ? rom.Word(0xcba2) - 0x400 : 0);
                            Compare("Vire Z", (int)vire.Npc.ScriptDrawOffset.Y, unchecked((sbyte)rom[page + 0x4f]));
                            Compare("animation counter", vire.Npc.CurrentAnimationCounter, rom[page + 0x60]);
                            Compare("visible", vire.Npc.Visible ? 1 : 0, rom[page + 0x5a] >> 7);
                            if (poses.Add(rom.Word(page + 0x5e)))
                            {
                                var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(vire.Npc, "_scriptAnimation")[vire.Npc.CurrentAnimationFrame];
                                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40, Context(), tileBase);
                            }
                        }
                    }
                    foreach (int cue in new[] { 0x6c, 0x85, 0xbb, 0x39, 0x74, 0x98, 0x36, 0x4c })
                        Compare($"sound ${cue:x2}", sounds.Requests.Count(c => c == cue), rom.Sounds.Count(c => c == cue));
                });
            }

            Step(6);
            Compare("entry tile", s.Room.Layout[chest], (flags & 0x20) == 0 ? 0xf1 : 0xf0);
            if ((flags & 0x20) == 0)
            {
                Step(20, direction: Vector2.Up);
                Step(press: true);
                Compare("open chest", s.Room.Layout[chest], 0xf0);
                if (!linked)
                {
                    for (int i = 0; i < 120 && !s.Dialogue.IsOpen; i++) Step();
                    Compare("seed reward", s.Inventory.GashaSeeds, 1);
                    FailIf(!s.Dialogue.IsOpen, $"{Context()} missing Gasha Seed text.");
                    s.Dialogue.Close();
                    rom.SetNativeByte(textActive, 0);
                    Step(5);
                    Compare("chest release", s.DisabledObjects, 0);
                    return;
                }
                void WithFullPool(Action run, bool releaseOneForRetry = false)
                {
                    // stage inert trade displays only in currently free interaction slots.
                    var held = new Queue<EnemyAiSlotReservation>();
                    var slots = s.Entities.InteractionSlots;
                    void ReleaseFirst()
                    {
                        var reservation = held.Dequeue();
                        int page = 0xd000 + slots.Release(reservation) * 256;
                        for (int i = 0x40; i < 0x80; i++) rom[page + i] = 0;
                        reservation.Node.Free();
                    }
                    try
                    {
                        while (s.Entities.InteractionSlotAvailable)
                        {
                            int slot = slots.FindFree(), page = 0xd000 + slot * 256;
                            Compare($"free slot {slot}", rom[page + 0x40], 0);
                            var reservation = new EnemyAiSlotReservation();
                            slots.Bind(reservation, slot);
                            held.Enqueue(reservation);
                            rom[page + 0x40] = 1;
                            rom[page + 0x41] = 0x5d;
                            rom[page + 0x42] = rom[page + 0x44] = 1;
                        }
                        run();
                        if (releaseOneForRetry)
                        {
                            ReleaseFirst();
                            Step();
                        }
                    }
                    finally
                    {
                        while (held.Count != 0) ReleaseFirst();
                    }
                }
                if (fullPool)
                {
                    WithFullPool(() => Step(31));
                    Compare("wrapped puff delay", rom[0xd246], 0xff);
                    Step(255);
                    Step(15);
                    Compare("Vire due next update", rom[0xd246], 1);
                    WithFullPool(() => Step());
                    Compare("chest retained", rom[0xd241], 0x90);
                    Step();
                    Compare("wrapped Vire delay", rom[0xd246], 0xff);
                    Step(255);
                    Compare("Vire initialized in later slot", rom[0xd344], 1);
                }
                foreach (int text in new[] { 0x2f10, 0x2f11 })
                {
                    for (int i = 0; i < 140 && !s.Dialogue.IsOpen; i++) Step();
                    Compare("Vire line", s.Dialogue.SourceTextId ?? -1, text);
                    Step(9);
                    s.Dialogue.Close();
                    rom.SetNativeByte(textActive, 0);
                }
                if (fullPool)
                {
                    // Vire must keep its own slot through both allocations. Only the helper fits.
                    WithFullPool(() =>
                    {
                        for (int i = 0; i < 60 && rom[0xd345] != 3; i++) Step();
                        Step(2);
                        Compare("Vire waiting for helper", rom[0xd345], 3);
                        Compare("control restored before retry", s.DisabledObjects, 0);
                    }, releaseOneForRetry: true);
                    Compare("jewel helper in earlier slot", rom[0xd242], 7);
                    Compare("helper deferred", rom[0xd244], 0);
                    Step();
                    Compare("helper initialized", rom[0xd244], 1);
                }
                Step(60);
                Compare("poses", poses.Count, 3);
                Compare("room music", s.Sound.NativeActiveMusic, rom.ReadNativeByte(0xcc51));
                Compare("control restored", s.DisabledObjects, 0);
                Compare("opened", s.Save.GetRoomFlags(group, room), 0x30);
            }
            if (!linked || (flags & 0x80) != 0) return;
            // stage the approach below the ledge, then walk into the jewel.
            s.Link.WarpTo(new(120, 108));
            rom.Word(0xd00c, 120 << 8);
            rom.Word(0xd00a, 108 << 8);
            for (int i = 0; i < 40 && !s.Dialogue.IsOpen; i++) Step(direction: Vector2.Down);
            FailIf(!s.Dialogue.IsOpen, $"{Context()} missing Pyramid Jewel text.");
            s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
            Step(5);
            Compare("collected", s.Save.GetRoomFlags(group, room), 0xb0);
        }
        finally { root.Free(); }
    }
}
