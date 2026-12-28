namespace Oracles;

public sealed partial class ValidationRoot
{
    private static readonly Vector2[] BrothersCover =
        [new(142, 100), new(88, 10), new(120, 72), new(88, 16), new(88, 20), new(56, 24)];

    [Godot.IgnoreMember]
    private void ValidateSeasonsBrothersChaseRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x6d);
            var data = new SeasonsTalkNpcDatabase();
            var stream = NativeObjectStreamDatabase.For(SeasonsGameContent.AssetRoot);
            var source = new NativeObjectStreamReader(stream, s.Memory, () => 0)
                .Read(stream.Root(1, 0x51)).Single(row => row.Id == 0x6d);
            int[] rooms = [0x51, 0x61, 0x71, 0x70, 0x60, 0x50, 0x60];
            s.Inventory.GiveTreasure(TreasureId.Shovel, 1);
            s.Inventory.EquipB(TreasureId.Shovel);
            s.Inventory.GiveTreasure(TreasureId.FoolsOre, 0);
            // first win, alternate patrol with full parts, ore, eighth win with and
            // without a missing ring, then a sighting and the actual restart warp.
            foreach (byte seed in new byte[] { 1, 0, 128, 4, 5, 3 })
            {
                if (seed is 4 or 5) s.Save.WriteField("wNumTimesPlayedStrangeBrothersGame", 7);
                if (seed == 5)
                    foreach (int ring in new[] { 0x3e, 0x3d, 0x1f, 0x1a }) s.Inventory.GrantAppraisedRingForDebug(ring);
                for (int step = seed is 1 or 0 or 3 ? 0 : 6; step < rooms.Length; step++)
                {
                    int room = rooms[step];
                    s.Save.SetGlobalFlag(0x10, step != 0);
                    bool catchLink = seed == 3;
                    var start = catchLink ? PackedPosition(0x38) : step == 6 ? PackedPosition(0x04) : BrothersCover[step];
                    s.Link.WarpTo(start);
                    s.LoadRoom(room, 0, group: 1);
                    s.Link.Face(Vector2I.Up);
                    var rom = new BraceletRom(s.Room, start, 0, 0xff, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(0xcc49, 1);
                    rom.SetNativeByte(0xcc4c, (byte)room);
                    rom.SetNativeByte(0xcd00, 1);
                    rom.SetNativeByte(0xcc51, (byte)s.Sound.NativeActiveMusic);
                    rom.SetNativeByte(0xcc62, (byte)s.Sound.NativeRoomMusic);
                    rom.SetNativeByte(0xccc5, 0xff);
                    if (step == 0) rom.ParseObjectAddress(0x6f7a);
                    else
                    {
                        // retained controller just after both screen departures, before its next visit.
                        var parent = s.Entities.TryAllocateInteraction(() => new SeasonsBrothersChase(s, data, source, s.Room))!;
                        foreach (var (offset, value) in new[] { (0x40, 0x83), (0x41, 0x6d), (0x44, 2), (0x46, step - 1), (0x7a, 3) })
                        {
                            parent.WriteByte(offset, value);
                            rom[0xd200 + offset] = (byte)value;
                        }
                        s.Memory.SetWramByte(0xcfd1, rom[0xcfd1] = (byte)rooms[step - 1]);
                        s.Memory.SetField("wcc84", 2);
                        rom.SetNativeByte(0xcc9e, 2);
                    }
                    s.Random.RestoreState(s.Random.CaptureState() with { Rng1 = seed, Rng2 = 0 });
                    bool fullParts = seed == 0 && step < 6;
                    if (fullParts)
                    {
                        // occupy every part slot so both detector allocations fail and all patrols finish.
                        for (int i = 0; i < 16; i++)
                        {
                            s.Entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Part));
                            rom[0xd0c0 + i * 256] = 1;
                        }
                    }
                    rom[0xff94] = seed;
                    rom[0xff95] = 0;
                    var sounds = s.Sound.AttachPlayRequestAudit();
                    s.Sound.ClearPlayRequestAudit();
                    int calls = s.Random.Calls;
                    int tick = 0;
                    string Context() => $"$6d seed={seed} step={step} update={tick}";
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{Context()} {field} ${actual:x} ROM ${expected:x}");
                    void Advance(int count, int keys = 0) => app.Step(count, Vector2.Zero,
                        keys == 2 ? ["item"] : [], keys == 2 ? ["item"] : [], batched: seed == 0, afterUpdate: () =>
                    {
                        tick++;
                        rom.UpdateLinkItems(s.Entities.FrameCounter, keys, interactions: true, parts: !fullParts);
                        Compare("RNG calls", s.Random.Calls - calls, rom.RandomCalls);
                        Compare("RNG low", s.Random.CaptureState().Rng1, rom[0xff94]);
                        Compare("RNG high", s.Random.CaptureState().Rng2, rom[0xff95]);
                        foreach (int cue in new[] { 0x0b, 0x4d, 0x77, 0x4c, rom.ReadNativeByte(0xcc62) })
                            Compare($"sound ${cue:x2}", sounds.Requests.Count(x => x == cue), rom.Sounds.Count(x => x == cue));
                        Compare("dig marker", s.Memory.ReadField("wccaa"), rom.ReadNativeByte(0xccc5));
                        Compare("room flags", s.Save.GetRoomFlags(1, room), rom.ReadNativeByte(0xc800 + room));
                        if (step == 6)
                        {
                            Compare("soil", s.Room.GetPackedStorageMetatile(0x42), rom[0xcf42]);
                            foreach (int a in new[] { 0xc680, 0xc682, 0xc683, 0xc6b4, 0xc6a7, 0xc6a8, 0xc6ba, 0xc5c0 })
                                Compare($"inventory ${a:x4}", s.Save.ReadWramByte(a), rom.ReadNativeByte(a));
                        }
                        foreach (string field in new[] { "wDisabledObjects", "wMenuDisabled", "wDisableScreenTransitions", "wcc84", "wTmpcfc0" })
                            Compare(field, s.Memory.ReadField(field), rom.ReadNativeByte(s.Memory.FieldAddress(field)));
                        foreach (int address in new[] { 0xcfd0, 0xcfd1 })
                            Compare($"WRAM ${address:x4}", s.Memory.ReadWramByte(address), rom.ReadNativeByte(address));
                        foreach (int address in new[] { 0xc6cc, 0xc6e3, 0xc65c, 0xc65d })
                            Compare($"save ${address:x4}", s.Save.ReadWramByte(address), rom.ReadNativeByte(address));
                        Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                            rom.ReadNativeByte(0xcba0) == 0 ? 0 : rom.Word(0xcba2) - 0x400);
                        for (int slot = 2; slot <= 4; slot++)
                        {
                            int page = 0xd000 + slot * 256;
                            var actor = s.Entities.InteractionSlots.Resolve(slot) as SeasonsBrothersChase;
                            Compare($"slot {slot}", actor is null ? 0 : 1, rom[page + 0x40] != 0 && rom[page + 0x41] == 0x6d ? 1 : 0);
                            if (actor is null) continue;
                            foreach (int offset in new[] { 0x40, 0x41, 0x42, 0x43, 0x44, 0x46, 0x47, 0x49, 0x4a, 0x4b, 0x4c, 0x4d,
                                0x4e, 0x4f, 0x50, 0x54, 0x55, 0x5a, 0x5c, 0x7a, 0x7b })
                                Compare($"${page+offset:x4}", actor.ReadByte(offset), rom[page + offset]);
                            if (slot == 2)
                            {
                                Compare("logic-only chase controller", actor.Npc.IsLogicOnly ? 1 : 0, 1);
                                Compare("controller animation counter", actor.ReadByte(0x60), rom[page + 0x60]);
                                Compare("controller animation parameter", actor.ReadByte(0x61), rom[page + 0x61]);
                                continue;
                            }
                            Compare($"animation {slot}", actor.Npc.CurrentAnimationCounter, rom[page + 0x60]);
                            if (tick % 32 == 1)
                            {
                                var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation")[actor.Npc.CurrentAnimationFrame];
                                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40, Context(), tileBase);
                            }
                        }
                    });
                    Advance(2);
                    for (int i = 0; i < 1600 && !s.Dialogue.IsOpen && s.Memory.ReadField("wDisableScreenTransitions") != 0; i++) Advance(1);
                    if (catchLink)
                    {
                        FailIf(s.Dialogue.SourceTextId != 0x2804, $"{Context()} missing detection.");
                        Advance(3);
                        s.Dialogue.Close();
                        rom.SetNativeByte(0xcba0, 0);
                        for (int i = 0; i < 120 && !s.Transitions.IsTransitioning; i++) Advance(1);
                        CheckSeasonsInteractionWarp(s, rom, Context());
                        for (int i = 0; i < 240 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                        FailIf(!s.Dialogue.IsOpen || s.RoomId != 0x51 || s.Dialogue.SourceTextId != 0x2805, $"Expected retry {s.RoomId:x2} {s.Link.Position}, text {s.Dialogue.SourceTextId:x4}.");
                        s.Dialogue.Close();
                        for (int i = 0; i < 80 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                        FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x2806, "Missing second retry line.");
                        s.Dialogue.Close();
                        app.Step(12, Vector2.Zero);
                        FailIf(s.DisabledObjects != 0 || !s.Save.HasGlobalFlag(0x10) || s.Save.HasGlobalFlag(0x11),
                            "Retry did not restart pursuit and release control.");
                        return;
                    }
                    if (step == 6)
                    {
                        FailIf(s.Dialogue.SourceTextId != 0x2803, $"{Context()} missing final text.");
                        Advance(3);
                        s.Dialogue.Close();
                        rom.SetNativeByte(0xcba0, 0);
                        Advance(100);
                        var prize = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                        int reward = seed switch { 1 => 0x17, 128 => 0x09, 4 => 0x2d, _ => 0x34 };
                        FailIf(s.DisabledObjects != 0 || s.Memory.ReadField("wDisableScreenTransitions") != 1 ||
                            rom[0xd241] != 0x6b || rom[0xd242] != 0x16, $"{Context()} lost the dig lock.");
                        if (reward == 0x09)
                            FailIf(prize != null || rom[0xd441] != 0x6b || rom[0xd442] != 9 || rom[0xd443] != 1,
                                $"{Context()} expected the repeat ore spot.");
                        else
                        {
                            if (prize == null) throw new InvalidOperationException($"{Context()} no buried treasure.");
                            var item = s.Entities.Treasures.GetObject(prize.Record.TreasureObject);
                            Compare("prize", item.TreasureId, reward);
                            Compare("graphic", item.Graphic, rom[0xd442]);
                            Compare("subid", item.SubId, rom[0xd443]);
                            if (reward == 0x2d) Compare("ring", prize.Record.InventoryParameter | 0x40, rom[0xd474]);
                            FailIf(prize.Visible || prize.Position != new Vector2(40, 72), $"{Context()} prize must start buried.");
                        }
                        // shovel right from the adjoining tile and let the reward bounce toward Link.
                        s.Link.WarpTo(new(28, 68));
                        s.Link.Face(Vector2I.Right);
                        rom.Word(0xd00c, 28 * 256);
                        rom.Word(0xd00a, 68 * 256);
                        rom[0xd008] = 1;
                        rom[0xd009] = 8;
                        Advance(1, 2);
                        Advance(45);
                        FailIf(s.Memory.ReadField("wDisableScreenTransitions") != 0, $"{Context()} dig failed to unlock the room.");
                        if (reward == 0x09)
                        {
                            var drop = s.Entities.Entities<ItemDropEffect>().Single();
                            Compare("ore drop", drop.SubId, 0x0e);
                            s.Link.WarpTo(new(61, 72));
                            rom.Word(0xd00c, 61 * 256);
                            rom.Word(0xd00a, 72 * 256);
                            int ore = s.Inventory.OreChunks;
                            Advance(28);
                            Compare("ore collected", s.Inventory.OreChunks, ore + 50);
                        }
                        else
                        {
                            s.Link.WarpTo(new(60, 72));
                            rom.Word(0xd00c, 60 * 256);
                            rom.Word(0xd00a, 72 * 256);
                            Advance(16);
                            FailIf(!s.Dialogue.IsOpen, $"{Context()} failed to collect prize ${reward:x2}.");
                            s.Dialogue.Close();
                            rom.SetNativeByte(0xcba0, 0);
                            Advance(8);
                        }
                    }
                    else
                    {
                        FailIf(s.Dialogue.IsOpen || s.Memory.ReadField("wDisableScreenTransitions") != 0, $"{Context()} pursuit incomplete at {s.Link.Position}.");
                        Advance(1);
                    }
                }
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsBrothersBranchesRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var data = new SeasonsTalkNpcDatabase();
            var stream = NativeObjectStreamDatabase.For(SeasonsGameContent.AssetRoot);
            var source = new NativeObjectStreamReader(stream, s.Memory, () => 0)
                .Read(stream.Root(1, 0x51)).Single(row => row.Id == 0x6d);
            BraceletRom Stage(int room)
            {
                var start = new Vector2(88, 24);
                s.Link.WarpTo(start);
                s.LoadRoom(room, 0, group: 1);
                var rom = new BraceletRom(s.Room, start, 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc49, 1);
                rom.SetNativeByte(0xcc4c, (byte)room);
                rom.SetNativeByte(0xcd00, 1);
                rom.SetNativeByte(0xcc51, (byte)s.Sound.NativeActiveMusic);
                if (room == 0x51) rom.ParseObjectAddress(0x6f7a);
                return rom;
            }
            var writes = new List<(int Address, byte Value)>();
            s.Entities.NativeSoundAllocationAliasWritten += (address, value) => writes.Add((address, value));
            foreach (int available in new[] { 0, 1 })
            {
                s.Save.SetGlobalFlag(0x10, false);
                var native = Stage(0x51);
                FillBrotherSlots(s, native, available);
                s.Sound.WriteNativeAllocationAlias(0xc03f, 0x12);
                native.SetNativeByte(0xc03f, 0x12);
                writes.Clear();
                native.AdvanceInteractions(s.FrameCounter + 1);
                app.Step(1, Vector2.Zero);
                FailIf(writes.Count != (2 - available) * 4 || writes[^2].Value != 2 ||
                    writes.TakeLast(4).Any(entry => entry.Value != native.ReadNativeByte(entry.Address)) ||
                    s.Entities.EntityAdapters<SeasonsBrothersChase>().Count() != available + 1 ||
                    s.Memory.ReadField("wDisableScreenTransitions") != 1,
                    $"$6d with {available} child slots must preserve the unchecked spawn writes and stay locked.");
            }

            var duplicate = Stage(0x51);
            duplicate.AdvanceInteractions(s.FrameCounter + 1);
            app.Step(1, Vector2.Zero);
            FailIf(duplicate[0xd240] != 0 || s.Entities.EntityAdapters<SeasonsBrothersChase>().Any(),
                "$6d must refuse a second controller while the pursuit is active.");

            // retained controller entering the wrong room after both departures.
            var wrong = Stage(0x50);
            var parent = s.Entities.TryAllocateInteraction(() => new SeasonsBrothersChase(s, data, source, s.Room))!;
            foreach (var (offset, value) in new[] { (0x40, 0x83), (0x41, 0x6d), (0x44, 2), (0x7a, 3) })
            {
                parent.WriteByte(offset, value);
                wrong[0xd200 + offset] = (byte)value;
            }
            s.Memory.SetWramByte(0xcfd1, wrong[0xcfd1] = 0x51);
            s.Memory.SetField("wcc84", 2);
            wrong.SetNativeByte(0xcc9e, 2);
            var sounds = s.Sound.AttachPlayRequestAudit();
            s.Sound.ClearPlayRequestAudit();
            wrong.AdvanceInteractions(s.FrameCounter + 1);
            app.Step(2, Vector2.Zero);
            FailIf(!parent.Finished || wrong[0xd240] != 0 || s.Memory.ReadField("wcc84") != wrong.ReadNativeByte(0xcc9e) ||
                s.Save.ReadWramByte(0xc6cc) != wrong.ReadNativeByte(0xc6cc) ||
                !sounds.Requests.Contains(wrong.ReadNativeByte(0xcc51)), "$6d wrong turn must end the route and resume music.");

            s.Save.SetGlobalFlag(0x10, false);
            s.Inventory.GiveTreasure(TreasureId.Flute, 0);
            s.Inventory.EquipB(TreasureId.Flute);
            var flute = Stage(0x51);
            flute.InitializeWalkingAnimation();
            for (int i = 0; i < 10; i++)
            {
                app.Step(1, Vector2.Zero, i == 6 ? ["item"] : [], i == 6 ? ["item"] : []);
                flute.UpdateLinkItems(s.Entities.FrameCounter, i == 6 ? 2 : 0, interactions: true, parts: true);
                foreach (int address in new[] { 0xcca7, 0xcfc0, 0xd244, 0xd344, 0xd349, 0xd444, 0xd449 })
                {
                    int actual = address < 0xd000 ? s.Memory.ReadWramByte(address) :
                        ((SeasonsBrothersChase)s.Entities.InteractionSlots.Resolve((address >> 8) & 15)!).ReadByte(address & 255);
                    FailIf(actual != flute.ReadNativeByte(address),
                        $"Instrument sighting update {i} byte ${address:x4} ${actual:x2} ROM ${flute.ReadNativeByte(address):x2}.");
                }
            }
            FailIf(s.Dialogue.SourceTextId != 0x2804, "Playing an instrument must alert both brothers.");
            s.Dialogue.Close();
            s.Memory.SetField("wLinkPlayingInstrument", 0);

            // $6b:$09 with var03 zero suppresses a previously collected placement.
            foreach (bool collected in new[] { false, true })
            {
                s.Save.SetRoomFlag(1, 0x3a, 0x20, collected);
                var ore = Stage(0x3a);
                ore.ParseObjectAddress(0x6f34);
                ore.AdvanceInteractions(s.FrameCounter + 1);
                app.Step(1, Vector2.Zero);
                FailIf(s.Memory.ReadField("wccaa") != ore.ReadNativeByte(0xccc5) ||
                    s.Entities.EntityAdapters<SeasonsBuriedPrize>().Any() == collected,
                    $"$6b:$09 placed ore marker differs with collected={collected}.");
            }
        }
        finally { root.Free(); }
    }

    private static void FillBrotherSlots(SeasonsGameplaySession s, BraceletRom rom, int available)
    {
        // initialized $5d displays hold all but the requested number of slots.
        while (s.Entities.InteractionSlotAvailable && s.Entities.InteractionSlots.FindFree() < ObjectSlotPool.Capacity - available)
        {
            int page = 0xd000 + s.Entities.InteractionSlots.FindFree() * 256;
            var effect = new StationaryDebrisEffect();
            effect.Initialize(s.Entities.AssetRoot, new(24, 24), 0);
            s.Entities.AddEntity(new InteractionSlotValidationEntity(effect, static _ => { }));
            rom[page + 0x40] = rom[page + 0x42] = rom[page + 0x44] = 1;
            rom[page + 0x41] = 0x5d;
        }
    }

    private void FollowStrangeBrothers(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        void Walk(Vector2 origin, Vector2 direction, int group, int room)
        {
            s.Link.WarpTo(origin);
            for (int i = 0; i < 80 && !s.Transitions.IsTransitioning && !s.Scrolling; i++) app.Step(1, direction);
            for (int i = 0; i < 260 && (s.Transitions.IsTransitioning || s.Scrolling); i++) app.Step(1, Vector2.Zero);
            FailIf(s.Rooms.ActiveGroup != group || s.RoomId != room, $"Expected {group}:{room:x2} from {origin}, reached {s.Rooms.ActiveGroup}:{s.RoomId:x2} at {s.Link.Position}.");
        }
        void Text(int text)
        {
            for (int i = 0; i < 300 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text, $"Expected TX_{text:x4}, saw TX_{s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
        }
        Walk(new(12, 24), Vector2.Left, 1, 0x52);
        Walk(PackedPosition(0x41), Vector2.Up, 3, 0xb2);
        Text(0x2801);
        Text(0x2802);
        app.Step(80, Vector2.Zero);
        Walk(new(12, 40), Vector2.Left, 3, 0xb1);
        Walk(new(128, 104), Vector2.Down, 1, 0x51);
        Vector2[] exits = [new(88, 116), new(72, 116), new(12, 72), new(56, 12), new(120, 12), new(72, 116)];
        Vector2[] moves = [Vector2.Down, Vector2.Down, Vector2.Left, Vector2.Up, Vector2.Up, Vector2.Down];
        int[] rooms = [0x61, 0x71, 0x70, 0x60, 0x50, 0x60];
        for (int i = 0; i < rooms.Length; i++)
        {
            // stage cover on each map. Keep both live detectors through the full patrol.
            s.Link.WarpTo(BrothersCover[i]);
            FailIf(s.Collision.Collides(BrothersCover[i]), $"Invalid cover on pursuit screen {i}.");
            app.Step(1, Vector2.Zero);
            for (int j = 0; j < 1650 && !s.Dialogue.IsOpen && s.Memory.ReadField("wDisableScreenTransitions") != 0; j++)
            {
                if (i == 1 && j == 630) s.Link.WarpTo(new(24, 88));
                app.Step(1, Vector2.Zero);
            }
            FailIf(s.Dialogue.IsOpen || s.Memory.ReadField("wDisableScreenTransitions") != 0, $"Pursuit stopped on step {i}, TX_{s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}.");
            Walk(exits[i], moves[i], 1, rooms[i]);
        }
        Text(0x2803);
        app.Step(100, Vector2.Zero);
        s.Inventory.GiveTreasure(TreasureId.Shovel, 1);
        s.Inventory.EquipB(TreasureId.Shovel);
        s.Link.WarpTo(new(28, 68));
        s.Link.Face(Vector2I.Right);
        app.Step(1, Vector2.Zero, ["item"], ["item"]);
        app.Step(46, Vector2.Zero);
        app.Step(30, Vector2.Right);
        Text(0x37);
        app.Step(4, Vector2.Zero);
        FailIf(!s.Inventory.HasTreasure(0x17) || s.Inventory.HasTreasure(0x1e) || s.DisabledObjects != 0 ||
            !s.Save.HasRoomFlag(1, 0x60, 0x20), "The recovered Feather must replace Fool's Ore and release control.");
    }
}
