namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDragonKeyholeRom()
    {
        const byte summer = 1;
        foreach (bool batched in new[] { false, true })
        foreach (var (hasKey, full, season) in new (bool, bool, byte)[]
        {
            (true, false, summer), (false, false, summer), (true, true, summer),
            (true, false, 0), (true, false, 2), (true, false, 3)
        })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
                const int above = 0x0d, entrance = 0x1d, key = 0x44;
                const int foot = 0x23, cutsceneTile = 0xcc, summerVine = 0xdd;
                const int slot = 0xd240, scroll = 0xcd00, tail = 0xffa3;
                s.Inventory.GiveTreasure(hasKey ? key : SeasonsTreasureId.FloodgateKey, 1);
                s.LoadRoom(above, season);
                var start = PackedPosition(0x23);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero);
                var controller = s.Entities.EntityAdapters<SeasonsDragonKeyholeRoomEntity>().Single();
                var rom = new BraceletRom(s.Room, start, 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                // The checkpoint already has an object graphics cache from
                // its previous room. Seed identical initial native residency,
                // so a later cold/warm banner is not decided by fixture setup.
                int initialGraphics = s.Memory.FieldAddress("wLoadedObjectGfx");
                for (int i = -2; i < 16; i++)
                    rom.SetNativeByte(initialGraphics + i, s.Memory.ReadWramByte(initialGraphics + i));
                rom.InitializeWalkingAnimation();
                var graphics = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
                graphics[0xcc4c] = graphics[0xcc4b] = above;
                graphics[0xcc4e] = season;
                graphics[0xcd2a] = 0xff;
                graphics.Call(0x381a, 0); // loadTilesetData
                graphics.Call(0x3737, 0); // loadTilesetGraphics
                graphics.Call(0x3836, 0); // loadTilesetAndRoomLayout
                rom.LoadTileMappings(Enumerable.Range(0xd000, 0x800).Select(p => graphics.BankByte(3, p)).ToArray());
                foreach (int p in new[] { 0x62, 0x63, 0x64, 0x72, 0x73, 0x74 })
                    FailIf(s.Room.GetPackedStorageMetatile((byte)p) != graphics[0xcf00+p],
                        $"Closed Dragon Key waterfall layout differs at ${p:x2}.");
                // both rooms use the same seasonal graphics and D4 header, with different palettes.
                graphics[0xcc4c] = graphics[0xcc4b] = entrance;
                graphics.Call(0x381a, 0);
                graphics.Call(0x3737, 0);
                rom[0xcc2d] = rom[0xcc2e] = 0;
                rom[0xcc32] = season;
                rom[scroll] = rom[0xcd01] = 1;
                rom[0xcd0a] = 20;
                rom[0xcd0b] = 16;
                rom[0xcd28] = 9; // resident D4 entrance graphics
                rom[0xd01a] = 0xc2;
                foreach (string field in new[] { "wPushingAgainstTileCounter", "wLinkPushingDirection", "wInformativeTextsShown" })
                    rom.SetNativeByte(s.Memory.FieldAddress(field), s.Memory.ReadField(field));
                rom.SetNativeByte(0xcc51, (byte)s.Sound.NativeActiveMusic);
                rom.SetNativeByte(0xcc62, (byte)s.Sound.NativeRoomMusic);
                rom.ParseObjectAddress(0x6941); // $11:6941 group0Map0dObjectData
                rom.AdvanceInteractions(s.FrameCounter);
                FailIf(rom[slot] != 3 || rom[slot+1] != 0x6b || rom[slot+2] != 3 || !controller.CanTrigger,
                    "Seasons $0:0d must initialize reserved INTERAC $6b:$03 in slot 2.");
                // staged occupied slots. Native $18 in its hold state stays
                // allocated until the mask freezes these non-always-updating slots.
                while (full && s.Entities.InteractionSlotAvailable)
                {
                    var filler = s.Entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Interaction));
                    int address = 0xd040 + s.Entities.InteractionSlots.RequireIndex(filler) * 256;
                    rom[address] = 1;
                    rom[address+1] = 0x18;
                    rom[address+4] = 2;
                    rom[address+6] = 0xff;
                }
                var seed = s.Random.CaptureState();
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                var sounds = s.Sound.AttachPlayRequestAudit();
                int updates = 0, interleaved = 0, scrollUpdates = 0;
                string[] fields = ["wLinkForceState", "wMenuDisabled", "wDisabledObjects", "wScrollMode", "wTmpcfc0"];
                void Step(int count, Vector2 input = default) => app.Step(count, input, batched: batched, afterUpdate: () =>
                {
                    string context = $"Seasons $6b:$03 update {++updates}, season={season}, key={hasKey}, full={full}, batch={batched}";
                    rom[tail] = 0;
                    rom.UpdateLinkItems(s.FrameCounter, input == Vector2.Up ? 0x40 : 0, interactions: true);
                    if (rom[scroll] == 8)
                    {
                        rom[0xff40] = 0x80;
                        scrollUpdates++;
                        // leave protection active across the real camera scroll and object mask.
                        if (scrollUpdates == 1)
                        {
                            s.Link.ApplyInteractionInvincibility(3);
                            rom[0xd02b] = 0xfd;
                        }
                        else
                            FailIf(s.Link.InvincibilityFrames != unchecked((sbyte)rom[0xd02b]),
                                $"{context}: scroll invincibility {s.Link.InvincibilityFrames}/{unchecked((sbyte)rom[0xd02b])}.");
                        rom.AdvanceRoomReveal();
                        rom[0xff40] = 0;
                        foreach (int address in new[] { 0xcd04, 0xcd05, 0xcd06 })
                            FailIf(s.Memory.ReadWramByte(address) != rom[address],
                                $"{context}: scroll ${address:x4} = {s.Memory.ReadWramByte(address)}/{rom[address]}.");
                    }
                    else
                    {
                        interleaved += CompareFloodgateGraphics(rom, s.Room, rom[tail], updates);
                        rom.AdvanceChangedTiles();
                        CompareFloodgateGraphics(rom, s.Room, rom[tail], updates);
                        // the last interleaved row exposes only the upper half until ss_settile.
                        if (interleaved == 15)
                            CheckSeasonsTilePixels(s.Room, graphics, foot, cutsceneTile,
                                rom[0xcf00 + foot] == cutsceneTile ? 16 : 8);
                    }
                    if ((rom[scroll] & 5) != 0) rom.AdvanceScreenShake();
                    foreach (string field in fields)
                        FailIf(s.Memory.ReadField(field) != rom.ReadNativeByte(s.Memory.FieldAddress(field)),
                            $"{context}: {field} = ${s.Memory.ReadField(field):x2}/${rom.ReadNativeByte(s.Memory.FieldAddress(field)):x2}.");
                    foreach (int address in new[] { slot, slot+4, slot+6 })
                        FailIf(s.Memory.ReadWramByte(address) != rom[address],
                            $"{context}: ${address:x4} = {s.Memory.ReadWramByte(address)}/{rom[address]}.");
                    const int sprite = 0xd340;
                    var effect = s.Entities.Entities<OverworldKeyUseEffect>().SingleOrDefault();
                    FailIf((effect != null) != (rom[sprite] != 0 && rom[sprite+2] == 2) || effect != null &&
                        (s.Entities.InteractionSlot(effect) != 3 || rom[sprite+1] != 0x18 || rom[sprite+2] != 2 ||
                        effect.State != rom[sprite+4] || effect.Counter != rom[sprite+6] ||
                        (effect.ZFixed & 0xffff) != rom.Word(sprite+0x0e) || (effect.SpeedZ & 0xffff) != rom.Word(sprite+0x14)),
                        $"{context}: key sprite state {effect?.State}/{rom[sprite+4]}, counter {effect?.Counter}/{rom[sprite+6]}.");
                    if (effect is not null)
                    {
                        var physical=TasObjectSlots.CaptureSlot(root._gameplaySession!,s.Link,true, "interaction", 3).fields;
                        foreach(var (field,offset) in new (string,int)[]{("enabled",0),("visible_flags",0x1a)})
                            FailIf(!physical.TryGetValue(field,out var value)||Convert.ToInt32(value)!=rom[sprite+offset],
                                context + $": source key sprite {field} differs.");
                        if(effect.State!=0)
                        {
                            FailIf(!physical.TryGetValue("speed_z",out var velocity)||(Convert.ToInt32(velocity)&0xffff)!=rom.Word(sprite+0x14),
                                context + ": source key sprite velocity differs.");
                            FailIf(!physical.TryGetValue("oam_flags",out var palette)||Convert.ToInt32(palette)!=rom[sprite+0x1c],
                                context + $": source key sprite palette {palette}/{rom[sprite+0x1c]} differs.");
                        }
                    }
                    if (effect is { State: not 0 })
                    {
                        byte header = InteractionGraphicsHeaders.For(s.Rooms.AssetRoot).Get(InteractionId.OverworldKeySprite, effect.SubId);
                        int gfx = s.Memory.FieldAddress("wLoadedObjectGfx");
                        FailIf(!Enumerable.Range(0, 8).Any(i => rom.ReadNativeByte(gfx + i*2) == header && rom.ReadNativeByte(gfx + i*2+1) != 0) ||
                            !Enumerable.Range(0, 8).Any(i => s.Memory.ReadWramByte(gfx + i*2) == header && s.Memory.ReadWramByte(gfx + i*2+1) != 0),
                            context + $": initialized key must lease original header ${header:x2}; native [{string.Join(',',Enumerable.Range(0,16).Select(i=>rom.ReadNativeByte(gfx+i).ToString("x2")))}], clone [{string.Join(',',Enumerable.Range(0,16).Select(i=>s.Memory.ReadWramByte(gfx+i).ToString("x2")))}].");
                    }
                    FailIf(s.RoomId != rom.ReadNativeByte(0xcc4c) || s.Save.GetRoomFlags(0, above) != rom[0xc70d] ||
                        s.Save.GetRoomFlags(0, entrance) != rom[0xc71d],
                        $"{context}: room {s.RoomId:x2}/{rom.ReadNativeByte(0xcc4c):x2}, flags {s.Save.GetRoomFlags(0,above):x2}/{rom[0xc70d]:x2}, {s.Save.GetRoomFlags(0,entrance):x2}/{rom[0xc71d]:x2}.");
                    FailIf(s.Link.PrecisePosition != new Vector2(rom.Word(0xd00c)/256f, rom.Word(0xd00a)/256f) ||
                        s.Link.BackgroundScrollActive != (rom[0xd004] == 0x0e) || s.Link.Visible != ((rom[0xd01a] & 0x80) != 0) ||
                        OracleObjectMath.StrictCardinalDirectionIndex(s.Link.FacingVector) != rom[0xd008],
                        $"{context}: Link {s.Link.Position}, state {rom[0xd004]:x2}, visible {s.Link.Visible}/{rom[0xd01a]:x2}, direction {rom[0xd008]}.");
                    var rng = s.Random.CaptureState();
                    FailIf(rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95] || rng.Calls - seed.Calls != rom.RandomCalls ||
                        s.Entities.ScreenShakeCounter != rom[0xcd18] || s.Entities.HorizontalScreenShakeCounter != rom[0xcd19],
                        $"{context}: draws {rng.Calls-seed.Calls}/{rom.RandomCalls}, shake {s.Entities.ScreenShakeCounter},{s.Entities.HorizontalScreenShakeCounter}/{rom[0xcd18]},{rom[0xcd19]}.");
                    FailIf(!sounds.Requests.SequenceEqual(rom.Sounds) || s.Sound.NativeActiveMusic != rom.ReadNativeByte(0xcc51) ||
                        s.Sound.NativeRoomMusic != rom.ReadNativeByte(0xcc62),
                        $"{context}: room music {s.Sound.NativeRoomMusic}/{rom.ReadNativeByte(0xcc62)}, sounds [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                    int first = s.RoomId == above ? 0x62 : 0x02;
                    for (int row = first; row <= (s.RoomId == above ? 0x72 : 0x22); row += 16)
                    for (int p = row; p < row + 3; p++)
                        FailIf(s.Room.GetPackedStorageMetatile((byte)p) != rom[0xcf00+p] ||
                            s.Room.GetTerrainInfo(PackedPosition(p)).Collision != rom[0xce00+p],
                            $"{context}: tile ${p:x2} = ${s.Room.GetPackedStorageMetatile((byte)p):x2}/${rom[0xcf00+p]:x2}, collision {s.Room.GetTerrainInfo(PackedPosition(p)).Collision}/{rom[0xce00+p]}.");
                });
                if (!hasKey)
                {
                    while (!s.Dialogue.IsOpen && updates < 48) Step(1, Vector2.Up);
                    FailIf(!s.Dialogue.IsOpen || !controller.CanTrigger || rom.ReadNativeByte(0xcba0) == 0 ||
                        s.Save.HasRoomFlag(0, above, 0x80), "Wrong key must produce the hint and leave $6b:$03 waiting.");
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                    // stage the west edge. Enabled $03 survives the scroll and
                    // state 1 deletes itself on the first normal visit outside $0d.
                    s.Link.WarpTo(new(6, 40));
                    s.Link.Face(Vector2I.Left);
                    app.Step(1, Vector2.Left);
                    FailIf(!s.Scrolling || s.RoomId != 0x0c, "Expected the west exit from $0:0d to $0:0c.");
                    rom.BeginScroll();
                    rom[0xcc30] = 0x0c;
                    app.Step(s.Transitions.ScrollTotalFrames, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.AdvanceInteractions(++updates);
                        FailIf(controller.Finished || rom[slot] != 3 || s.Memory.ReadWramByte(slot) != 3,
                            "The reserved Dragon Key controller must survive every outgoing scroll update.");
                    });
                    rom.FinishScroll();
                    rom[scroll] = 1;
                    app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.AdvanceInteractions(++updates);
                        FailIf(!controller.Finished || rom[slot] != 0 || s.Entities.InteractionSlots.Resolve(2) != null,
                            "The Dragon Key controller must retire after leaving $0:0d.");
                    });
                    continue;
                }
                Step(32, Vector2.Up);
                Step(160);
                while (rom.ReadNativeByte(0xcc67) == 0 && updates < 500) Step(1);
                FailIf(!controller.Finished || scrollUpdates == 0 || interleaved != 15 || s.DisabledObjects != 0 ||
                    !s.Inventory.HasTreasure(key), $"Dragon Key reveal incomplete at {updates}, scroll={scrollUpdates}, tiles={interleaved}.");
                CheckSeasonsInteractionWarp(s, rom, "Dragon Key return");
                // the US script uses $cc even in summer, where this looks like yellow bricks.
                FailIf(rom[0xcf00 + foot] != cutsceneTile, $"Unexpected D4 reveal tile ${rom[0xcf00 + foot]:x2}.");
                CheckSeasonsTilePixels(s.Room, graphics, 0x13, rom[0xcf13]);
                rom.ApplyRequestedWarp();
                app.Step(32, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    rom.AdvancePaletteThread();
                    rom.UpdateFadeOutWarp();
                    FailIf(s.RoomId != rom.ReadNativeByte(0xcc4c), "Dragon Key return loaded the room on a different fade update.");
                });
                // Keep the native season banner independent of the atomic Link
                // CPU, which cannot run the banner's palette-upload thread.
                // Its own original interaction determines whether a cold
                // graphics admission adds a display-only palette visit.
                int graphicsAddress = s.Memory.FieldAddress("wLoadedObjectGfx");
                var bannerNative = new RoomInfoRom(s.Save, s.Room,
                    rom.ReadNativeByte(s.Memory.FieldAddress("wLoadingRoomPack")), season, coldGraphics: true);
                var nativeGraphics = Enumerable.Range(0, 16).Select(i => rom.ReadNativeByte(graphicsAddress + i)).ToArray();
                bannerNative.SeedGraphics(rom.ReadNativeByte(graphicsAddress - 2), nativeGraphics);
                bool bannerAlive = bannerNative.TryDisplay();
                app.Step(35, Vector2.Down, batched: batched, afterUpdate: () =>
                {
                    rom.AdvancePaletteThread();
                    rom.UpdateLinkItems(++updates, 0x80);
                    if (bannerAlive)
                    {
                        var prior = Enumerable.Range(0, 8).Select(i => bannerNative.GraphicsByte(2*i)).ToHashSet();
                        bannerNative.Update();
                        int transfers = Enumerable.Range(0, 8).Select(i => bannerNative.GraphicsByte(2*i))
                            .Count(header => header != 0 && !prior.Contains(header));
                        for (int transfer = 0; transfer < transfers; transfer++) rom.AdvancePaletteThread();
                        bannerAlive = bannerNative[0] != 0;
                    }
                    Vector2 native = new(rom.Word(0xd00c)/256f, rom.Word(0xd00a)/256f);
                    FailIf(s.Transitions.IsTransitioning != (rom.ReadNativeByte(0xc4ab) != 0) ||
                        s.Link.PrecisePosition != native || s.DisabledObjects != rom.ReadNativeByte(0xcca4),
                        $"Dragon Key return {updates} season={season}, key={hasKey}, full={full}, batch={batched}: Link {s.Link.PrecisePosition}/{native}, fade {s.Transitions.IsTransitioning}/{rom.ReadNativeByte(0xc4ab)}, mask {s.DisabledObjects}/{rom.ReadNativeByte(0xcca4)}; native initial gfx [{string.Join(',',nativeGraphics.Select(x=>x.ToString("x2")))}], banner gfx [{string.Join(',',Enumerable.Range(0,16).Select(i=>bannerNative.GraphicsByte(i).ToString("x2")))}], clone [{string.Join(',',Enumerable.Range(0,16).Select(i=>s.Memory.ReadWramByte(graphicsAddress+i).ToString("x2")))}].");
                });
                FailIf(s.Transitions.IsTransitioning || s.RoomId != above || s.Link.Position.Y <= start.Y ||
                    !s.Link.Visible || s.Link.BackgroundScrollActive || s.Entities.EntityAdapters<SeasonsDragonKeyholeRoomEntity>().Any() ||
                    s.Memory.ReadField("wRoomStateModifier") != season, $"Dragon Key warp must return Link to $0:0d/$23 in season {season}, got {s.Memory.ReadField("wRoomStateModifier")}.");
                s.LoadRoom(entrance, season);
                graphics[0xc71d] = 0x80;
                graphics.Call(0x3836, 0); // reload the opened layout independently of the simple script
                int reopened = graphics[0xcf00 + foot];
                FailIf(reopened != (season == summer ? summerVine : cutsceneTile) ||
                    s.Room.GetPackedStorageMetatile(foot) != reopened,
                    $"D4 re-entry in season {season} at $23 differs from ROM tile ${reopened:x2}.");
                CheckSeasonsTilePixels(s.Room, graphics, foot, reopened);
                FailIf(s.Room.GetPackedStorageMetatile(0x13) != 0xee || !disk.SequenceEqual(root.FileSlotSnapshot(0, OracleGame.Seasons)),
                    "The entrance must remain open on re-entry without writing to disk.");
            }
            finally { root.Free(); }
        }
    }

    private static void CheckSeasonsTilePixels(OracleRoomData room, FrontendRom graphics,
        int position, int id, int visibleHeight = 16, bool useRoomMap = false)
    {
        using Image background = room.RenderBackground();
        for (int y = 0; y < visibleHeight; y++)
        for (int x = 0; x < 16; x++)
        {
            int mapping = useRoomMap
                ? 0xd800 + ((position >> 4) * 2 + y / 8) * 32 + (position & 15) * 2 + x / 8
                : 0xd000 + id * 8 + y / 8 * 2 + x / 8;
            int tile = graphics.BankByte(3, mapping), flags = graphics.BankByte(3, mapping + (useRoomMap ? 0x400 : 4));
            int bank = (flags >> 3) & 1;
            int address = 0x9000 + (sbyte)tile * 16 + ((flags & 0x40) == 0 ? y % 8 : 7 - y % 8) * 2;
            int bit = (flags & 0x20) == 0 ? 7 - x % 8 : x % 8;
            int shade = ((graphics.VramByte(bank, address) >> bit) & 1) |
                (((graphics.VramByte(bank, address + 1) >> bit) & 1) << 1);
            int palette = 0xde80 + (flags & 7) * 8 + shade * 2; // w2TilesetBgPalettes
            int expected = graphics.BankByte(2, palette) | graphics.BankByte(2, palette + 1) << 8;
            Color pixel = background.GetPixel((position & 15) * 16 + x, (position >> 4) * 16 + y);
            int actual = Mathf.RoundToInt(pixel.R * 31) | Mathf.RoundToInt(pixel.G * 31) << 5 |
                Mathf.RoundToInt(pixel.B * 31) << 10;
            FailIf(actual != (expected & 0x7fff),
                $"Seasons ${room.Group:x}:${room.Id:x2} season {room.TilesetStateModifier} at ${position:x2} tile ${id:x2} pixel ({x},{y}) " +
                $"VRAM {bank}:${address:x4} RGB555 ${actual:x4}/${expected:x4}.");
        }
    }
}
