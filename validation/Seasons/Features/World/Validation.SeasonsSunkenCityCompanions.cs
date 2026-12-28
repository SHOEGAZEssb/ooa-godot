namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CheckSunkenCityNpcGraphics(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var s = root._seasonsGameplay!;
        var world = session.Entities;
        var memory = s.Memory;
        const int room = 0x5d, cursor = 0xcc05, headers = cursor + 2;
        byte[] expected = [0x3f, 0x45, 0x38];
        FailIf(SeasonsNpcStoryState.SunkenStage(s.Save) != 0, "Sunken NPC graphics require the first story state.");
        foreach (bool warm in new[] { false, true })
        {
            world.Clear();
            world.RefreshRoomObjectGraphicsOwners();
            s.LoadRoom(room, 0);
            s.Link.WarpTo(new(24, 64));
            var native = new BraceletRom(s.Room, s.Link.PrecisePosition, ObjectDirection.Right, 0xff, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.SetNativeByte(memory.FieldAddress("wActiveGroup"), 0);
            native.SetNativeByte(memory.FieldAddress("wActiveRoom"), room);
            native.SetNativeByte(memory.FieldAddress("wScrollMode"), 1);
            native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
            world.ObjectGraphics.ClearResidentHeaders();
            memory.SetWramByte(cursor, 0);
            native.SetNativeByte(cursor, 0);
            for (int i = 0; i < 16; i++)
            {
                byte value = warm && i < expected.Length * 2 && (i & 1) == 0 ? expected[i / 2] : (byte)0;
                memory.SetWramByte(headers + i, value);
                native.SetNativeByte(headers + i, value);
            }
            for (int visit = 0; visit < 2; visit++)
            {
                native.AdvanceInteractions(world.FrameCounter);
                var transfers = new List<byte>();
                using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, s.Link, loadArrivalGraphics: visit == 0))
                    while (pass.MoveNext()) transfers.Add(pass.Current);
                byte[] coldTransfers = visit == 0 ? expected[..2] : expected[2..];
                FailIf(!transfers.SequenceEqual(warm ? Array.Empty<byte>() : coldTransfers),
                    $"Sunken NPC graphics visit {visit}, warm={warm}: transfers {string.Join(",", transfers.Select(h => h.ToString("x2")))}.");
                for (int i = 0; i < 16; i++)
                    FailIf(memory.ReadWramByte(headers + i) != native.ReadNativeByte(headers + i),
                        $"Sunken NPC graphics visit {visit}, warm={warm}: residency byte {i} " +
                        $"{memory.ReadWramByte(headers + i):x2}/{native.ReadNativeByte(headers + i):x2}.");
                FailIf(memory.ReadWramByte(cursor) != native.ReadNativeByte(cursor),
                    $"Sunken NPC graphics visit {visit}: native cursor differs.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSunkenCityCompanionsRom()
    {
        CheckSunkenCityBoundaryGates();
        WithGameplayCheckpoint(OracleGame.Seasons, CheckSunkenCityNpcGraphics);
        int fixture = 0;
        foreach (var (animal, assigned, text, voice) in new (byte, byte, int, int)[] {
            (0x0b, 0x0b, 0x2004, 0xc3), (0x0d, 0x0d, 0x220f, 0xc5),
            (0x0c, 0x0b, 0x211e, 0xc4), (0x0c, 0x0c, 0, 0), (0, 0x0b, 0, 0) })
        foreach (bool batched in RomHostSchedules(fixture++))
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var memory = s.Memory;
                var entry = new Vector2(0x18, 0x40);
                s.Inventory.AssignAnimalCompanion(assigned);
                s.Link.WarpTo(entry);
                if (animal != 0)
                {
                    CompanionRuntimeState.BeginAnimalRide(memory, s.Save, animal, entry, 1);
                    memory.SetWramByte(0xd110, 0x28);
                    memory.SetWramByte(0xd11a, 0x81);
                }
                s.LoadRoom(0x5d, 0);
                var actors = s.Entities.EntityAdapters<SeasonsCompanionInteraction>().ToArray();
                FailIf(!actors.Select(actor => actor.Npc.Record.SubId).SequenceEqual(new int[] { 2, 8 }),
                    "Sunken City must allocate both $71 placements in stream order.");

                // stage the retained rider and the two leading interactions independently of the port.
                var rom = new BraceletRom(s.Room, entry, 1, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                if (animal != 0)
                {
                    rom.SetNativeByte(0xcc48, 0xd1);
                    rom[0xd001] = 9;
                    rom[0xd100] = 3; rom[0xd101] = animal; rom[0xd104] = 5; rom[0xd108] = 1;
                    rom[0xd109] = 0xff; rom[0xd10b] = 0x40; rom[0xd10d] = 0x18;
                    rom[0xd110] = 0x28; rom[0xd11a] = 0x81; rom[0xd13c] = 0xff;
                }
                rom[0xd140] = rom[0xd240] = 1;
                rom[0xd141] = rom[0xd241] = 0x71;
                rom[0xd142] = 2; rom[0xd242] = 8;
                var sounds = s.Sound.AttachPlayRequestAudit();
                int tick = 0;
                void Step(bool west = false, int updates = 1) =>
                    app.Step(updates, west ? Vector2.Left : Vector2.Zero, batched: batched, afterUpdate: () => CompareUpdate(west));
                void CompareUpdate(bool west)
                {
                    rom.UpdateLinkItems(++tick, west ? 0x20 : 0, interactions: true);
                    string context = $"0:5d animal ${animal:x2}, update {tick}";
                    if (animal is 0x0b or 0x0d && tick > 1)
                        foreach (int address in new[] { 0xd106, 0xd107, 0xd108, 0xd109, 0xd10e, 0xd10f, 0xd114, 0xd115,
                            0xd120, 0xd121, 0xd122, 0xd123, 0xd130, 0xd131 })
                            FailIf(memory.ReadWramByte(address) != rom[address],
                                $"{context} ${address:x4} port {memory.ReadWramByte(address):x2} ROM {rom[address]:x2}.");
                    foreach (int address in new[] { 0xd100, 0xd103, 0xd104, 0xd10a, 0xd10b, 0xd10c, 0xd10d, 0xd13e, 0xd13f })
                        FailIf(memory.ReadWramByte(address) != rom[address],
                            $"{context} ${address:x4} port {memory.ReadWramByte(address):x2} ROM {rom[address]:x2}.");
                    FailIf(actors[0].Finished != (rom[0xd140] == 0) || actors[1].Finished != (rom[0xd240] == 0) ||
                        s.Dialogue.IsOpen != (rom.ReadNativeByte(0xcba0) != 0) || memory.ReadField("wMenuDisabled") != rom.ReadNativeByte(0xcc02) ||
                        memory.ReadField("wLinkObjectIndex") != rom.ReadNativeByte(0xcc48),
                        $"{context} slots {actors[0].Finished}/{actors[1].Finished} vs {rom[0xd140]}/{rom[0xd240]}, dialogue {s.Dialogue.IsOpen}/{rom.ReadNativeByte(0xcba0)}, menu {memory.ReadField("wMenuDisabled")}/{rom.ReadNativeByte(0xcc02)}.");
                }
                Step();
                if (text == 0)
                {
                    Step();
                    FailIf(actors.Any(actor => !actor.Finished) || s.Dialogue.IsOpen, "On foot or with permanent Dimitri both controllers must retire.");
                    continue;
                }
                if (animal != 0x0c) Step(updates: 16);
                while (!s.Dialogue.IsOpen && tick < 320) Step(animal == 0x0c);
                int romText = rom.ReadNativeByte(0xcba2) + (rom.ReadNativeByte(0xcba3) << 8) - 0x400;
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text || romText != text,
                    $"Sunken City expected TX_{text:x4}, got {s.Dialogue.SourceTextId:x4}/{romText:x4}.");
                if (animal == 0x0b)
                {
                    var body = s.Entities.Entities<RickyCompanionRoomEntity>().Single();
                    CheckSunkenCompanionPixels(rom, body.CurrentDrawTexture, body.NativeAnimation.CurrentOffset);
                }
                if (animal == 0x0d)
                {
                    var body = s.Entities.Entities<MooshCompanionRoomEntity>().Single();
                    CheckSunkenCompanionPixels(rom, body.CurrentDrawTexture, body.NativeAnimation.CurrentOffset);
                }
                app.Step(8, Vector2.Zero);
                FailIf(sounds.Requests.Count(cue => cue == voice) != 1, $"TX_{text:x4} must play ${voice:x2} once.");
                s.Dialogue.Close();
                rom.SetNativeByte(0xcba0, 0);
                Step();
                if (animal == 0x0c)
                {
                    FailIf(!s.Link.CompanionRideActive || rom[0xd104] != 5, "Dimitri must resume riding after the warning.");
                    Step();
                    for (int i = 0; i < 4 && !s.Dialogue.IsOpen; i++) Step(true);
                    FailIf(!s.Dialogue.IsOpen || rom[0xd104] != 0x0d, "Temporary Dimitri must warn again on another westward attempt.");
                    continue;
                }
                Step(updates: 32);
                while (rom[0xd100] != 0 && tick < 500) Step();
                FailIf(CompanionRuntimeState.AnyActive(memory) || s.Link.CompanionRideActive || s.Link.CompanionJumpActive ||
                    memory.ReadField("wRememberedCompanionId") != 0 || s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]),
                    $"TX_{text:x4} departure failed at {s.Link.Position}, ROM {rom[0xd00d]},{rom[0xd00b]}.");
                var landed = s.Link.Position;
                app.Step(8, Vector2.Right, batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++tick, 0x10, interactions: true);
                    FailIf(s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]),
                        $"TX_{text:x4} control return at {tick} Link {s.Link.Position}, ROM {rom[0xd00d]},{rom[0xd00b]}.");
                });
                FailIf(s.Link.Position.X <= landed.X, "Link must regain control after the companion leaves.");
                s.LoadRoom(0x5d, 0);
                app.Step(2, Vector2.Zero);
                FailIf(s.Dialogue.IsOpen || s.Entities.EntityAdapters<SeasonsCompanionInteraction>().Any(a => !a.Finished),
                    "Returning on foot must retire both $71 interactions without a second farewell.");
            }
            finally { root.Free(); }
        }
        foreach (byte animal in new byte[] { 0x0b, 0x0d })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var start = new Vector2(0x90, 0x40);
                s.Link.WarpTo(start);
                s.Inventory.AssignAnimalCompanion(animal);
                CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, animal, start, 1);
                s.Memory.SetWramByte(0xd11a, 0x81);
                s.LoadRoom(0x5c, 0);
                for (int i = 0; i < 80 && !s.Transitions.IsTransitioning; i++)
                {
                    app.Step(1, Vector2.Right);
                    // a rider still inside the keep trigger on its third visit must hear the toll first.
                    if (!s.Dialogue.IsOpen) continue;
                    FailIf(s.Dialogue.SourceTextId != 0x3f00, $"Unexpected text leaving 0:5c on animal ${animal:x2}.");
                    s.Dialogue.Close();
                }
                for (int i = 0; i < 120 && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                FailIf(s.RoomId != 0x5d || s.Transitions.IsTransitioning, $"Animal ${animal:x2} failed west entrance at {s.Link.Position}.");
                for (int i = 0; i < 300 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != (animal == 0x0b ? 0x2004 : 0x220f),
                    $"Animal ${animal:x2} failed pack arrival at {s.Link.Position} stage {s.Memory.ReadWramByte(0xd103)} speed {s.Memory.ReadWramByte(0xd110)}.");
                s.Dialogue.Close();
                for (int i = 0; i < 180 && CompanionRuntimeState.AnyActive(s.Memory); i++) app.Step(1, Vector2.Zero);
                FailIf(CompanionRuntimeState.AnyActive(s.Memory) || s.Memory.ReadField("wMenuDisabled") != 0,
                    $"Animal ${animal:x2} failed to leave after entering Sunken City from $5c.");
            }
            finally { root.Free(); }
        }
    }

    private void CheckSunkenCityBoundaryGates()
    {
        // isolate the interaction visit after the special-object pass, including the carried and biting cases.
        foreach (var (y, state, scroll, dying, stops) in new (byte, byte, byte, bool, bool)[] {
            (0x2f, 5, 1, false, false), (0x30, 2, 1, false, true), (0x4f, 8, 1, false, true),
            (0x50, 5, 1, false, false), (0x40, 5, 8, false, false), (0x40, 5, 1, true, false) })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var memory = s.Memory;
                var entry = new Vector2(15.5f, y);
                s.Inventory.AssignAnimalCompanion(0x0b);
                s.Link.WarpTo(entry);
                CompanionRuntimeState.BeginAnimalRide(memory, s.Save, 0x0c, entry, 3);
                s.LoadRoom(0x5d, 0);
                var rom = new BraceletRom(s.Room, entry, 3, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom[0xd140] = rom[0xd240] = 1;
                rom[0xd141] = rom[0xd241] = 0x71;
                rom[0xd142] = 2; rom[0xd242] = 8;
                rom[0xd100] = 3; rom[0xd101] = 0x0c; rom[0xd10b] = y; rom.Word(0xd10c, 0x0f80);
                memory.SpecialObjectSlotState = rom[0xd104] = state;
                memory.SetField("wScrollMode", rom[0xcd00] = scroll);
                rom.SetNativeByte(0xcc48, 0xd1);
                if (state == 2)
                {
                    memory.SetField("wLinkObjectIndex", 0xd0); rom.SetNativeByte(0xcc48, 0xd0);
                    memory.SetWramByte(0xd13c, 0);
                    s.Link.BeginCarriedObjectPose();
                    // dropLinkHeldItem leaves H pointing at the held object's page for the state $0d write.
                    memory.SetWramByte(0xd019, 0xd1);
                    rom.Word(0xd018, 0xd100);
                    memory.SetField("wLinkGrabState", 2); rom.SetNativeByte(0xcc75, 2);
                    memory.SetField("wLinkGrabState2", 0x40); rom.SetNativeByte(0xcc76, 0x40);
                }
                if (dying)
                {
                    memory.SetField("wLinkDeathTrigger", 1); rom.SetNativeByte(0xcc34, 1);
                    memory.SetField("wDisabledObjects", 1); rom.SetNativeByte(0xcca4, 1);
                }
                rom.AdvanceInteractions(1);
                s.Entities.UpdateNativeInteractionPass(s.Link, 1);
                FailIf(s.Dialogue.IsOpen != stops || (rom.ReadNativeByte(0xcba0) != 0) != stops ||
                    memory.SpecialObjectSlotState != rom[0xd104] || CompanionRuntimeState.Read(memory).XFixed != rom.Word(0xd10c) ||
                    memory.ReadField("wLinkGrabState") != rom.ReadNativeByte(0xcc75) ||
                    memory.ReadField("wLinkGrabState2") != rom.ReadNativeByte(0xcc76) || s.Link.IsCarryingObject ||
                    s.DisabledObjects != rom.ReadNativeByte(0xcca4) ||
                    s.Entities.EntityAdapters<SeasonsCompanionInteraction>().Any(a => !a.Finished) != (rom[0xd240] != 0),
                    $"Sunken City $71:$08 gate Y=${y:x2}, state ${state:x2}, scroll {scroll}, death {dying}.");
            }
            finally { root.Free(); }
        }
    }

    private void CheckSunkenCompanionPixels(BraceletRom rom, Texture2D texture, Vector2 offset)
    {
        // decode the farewell pose from the executed graphics index and Seasons' bank $06 pointers.
        var source = ValidationRom.LoadCleanUs(OracleGame.Seasons).Span;
        var (graphics, pointers) = rom[0xd101] == 0x0b ? (0x1a1bc, 0x1a431) : (0x1a72f, 0x1a94b);
        int frame = graphics + 3 * rom[0xd131];
        int tiles = 0x6c000 + ((source[frame + 1] | source[frame + 2] << 8) & 0x3fe0);
        int pointer = pointers + 2 * source[frame];
        int oam = 0x48000 + ((source[pointer] | source[pointer + 1] << 8) & 0x3fff);
        using var image = texture.GetImage();
        var opaque = new HashSet<Vector2I>();
        for (int cell = 0; cell < source[oam]; cell++)
        {
            int at = oam + 1 + cell * 4;
            int x = unchecked((sbyte)source[at + 1]) - 8 - (int)offset.X;
            int y = unchecked((sbyte)source[at]) - 16 - (int)offset.Y;
            int flags = source[at + 3];
            for (int row = 0; row < 16; row++)
            {
                int data = tiles + 16 * source[at + 2] + 2 * row;
                for (int bit = 0; bit < 8; bit++)
                    if (((source[data] | source[data + 1]) & (1 << bit)) != 0)
                        opaque.Add(new(x + ((flags & 0x20) == 0 ? 7 - bit : bit), y + ((flags & 0x40) == 0 ? row : 15 - row)));
            }
        }
        int width = image.GetWidth(), height = image.GetHeight();
        byte[]? pixels = image.GetFormat() == Image.Format.Rgba8 ? image.GetData() : null;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            FailIf((ReadValidationPixel(image, pixels, width, x, y).A > 0) != opaque.Remove(new(x, y)),
                $"Sunken City animal ${rom[0xd101]:x2} farewell pixel ({x},{y}) differs from ROM.");
        FailIf(opaque.Count != 0, "Sunken City farewell sprite clipped native pixels.");
    }
}
