namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveReturn()
    {
        foreach (bool linked in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                for (int i = 0; i < 4; i++) s.Inventory.GiveTreasure(TreasureId.Essence, i);
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.DebugTravel(4, 0x88);
                s.Link.WarpTo(new(120, 88));
                for (int i = 0; i < 200 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Up);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x0012 ||
                    !s.Save.HasRoomFlag(4, 0x88, 0x20) || s.Inventory.Essences != 0x1f,
                    $"Nurturing Warmth expected TX_0012 and mask $1f, got {s.Dialogue.SourceTextId:x4} and {s.Inventory.Essences:x2}.");
                s.Dialogue.Close();
                for (int i = 0; i < 1500 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                int advice = linked ? 0x172a : 0x170f;
                FailIf(s.Rooms.ActiveGroup != 0 || s.RoomId != 0x8a || !s.Dialogue.IsOpen ||
                    s.Dialogue.SourceTextId != advice || !s.Save.HasRoomFlag(0, 0x8a, 0x40),
                    $"Expected $0:8a and TX_{advice:x4}, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} and TX_{s.Dialogue.SourceTextId:x4}.");
                s.Dialogue.Close();
                if (linked) CheckFlamesOfDestruction(s, app);
                for (int i = 0; i < 180 && (s.DisabledObjects != 0 || s.Transitions.IsTransitioning || s.Fading); i++)
                    app.Step(1, Vector2.Zero);
                FailIf(linked != s.Save.HasGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen) || s.RoomId != 0x8a,
                    $"D5 linked scene flag or warp failed at {s.RoomId:x2}.");
                FailIf(s.DisabledObjects != 0 || s.Hud.StatusBarHidden || !s.Hud.Visible || !s.Link.Visible ||
                    !s.Link.NativeObjectSlotAllocated || s.Fading || s.Transitions.NativeRoomUsesFullScreen ||
                    s.Entities.NativeObjectPalettes != null ||
                    s.Entities.Entities<TwinrovaFlameRoomEntity>().Count != 0 || s.Entities.Entities<RitesWitch>().Count != 0,
                    "D5 Maku must release controls, HUD and the Room of Rites actors.");
                var before = s.Link.Position;
                app.Step(2, Vector2.Down);
                FailIf(s.Link.Position.Y <= before.Y, "Link must be able to walk away after the D5 return.");
                s.DebugTravel(4, 0x88);
                app.Step(4, Vector2.Zero);
                FailIf(s.Entities.Entities<DungeonEssence>().Any(e => e.Visible), "Nurturing Warmth returned after collection.");
            }
            finally { root.Free(); }
        }
    }

    private static void CheckFlamesOfDestruction(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        for (int i = 0; i < 250 && s.Memory.ReadWramByte(0xc2ef) != 0x10; i++) app.Step(1, Vector2.Zero);
        FailIf(s.Memory.ReadWramByte(0xc2ef) != 0x10 || s.RoomId != 0x8a, "Expected CUTSCENE $10 outside D5.");
        var rom = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
        rom.LoadHudGraphics(); // common gameplay palettes survive the room load.
        rom[0xc2ef] = 0x10;
        rom[0xcc4c] = 0x8a;
        rom[0xcc48] = rom[0xcd17] = 0xd0;
        rom[0xc6a2] = rom[0xc6a3] = 12;
        rom[0xcd00] = rom[0xcd04] = 2; // already standing outside, no pending screen load.
        rom[0xd000] = 1;
        int nextText = 0x5008;
        var displayedSprites = new int[8, 4];
        for (int tick = 0; tick < 480; tick++)
        {
            rom.AdvancePalette();
            rom.Call(0x5c31, 1); // cutscene10, including graphics, objects and applyWarpTransition2.
            app.Step(1, Vector2.Zero);
            int step = rom[0xcbb3];
            string where = $"Flame of Destruction +{tick} step {s.Memory.ReadField("wGenericCutscene.cbb3")}/{step}, " +
                $"room {s.Rooms.ActiveGroup}:{s.RoomId:x2}/{rom[0xcc49]}:{rom[0xcc4c]:x2}, palette {s.Transitions.NativePaletteFadeOffset}/{rom[0xc4ab]}:{rom[0xc2ff]:x2}.";
            if (rom[0xc2ef] == 3)
            {
                CheckRitesPixels(s, rom, displayedSprites, where);
                FailIf(nextText != 0x500d || !s.Save.HasGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen) ||
                    !s.Transitions.IsTransitioning || s.Memory.ReadField("wRoomStateModifier") != rom[0xcc4e] ||
                    s.Transitions.ActiveWarpDestinationPosition != rom[0xcc66] ||
                    s.Memory.ReadField("wMenuDisabled") != 0 || s.Memory.ReadWramByte(0xc2ef) != rom[0xc2ef], where);
                // cutscene03 polls the palette before the terminal visit releases the room load.
                for (int visit = 1; visit <= 140; visit++)
                {
                    rom.Call(0x59e7, 1);
                    rom.AdvancePalette();
                    app.Step(1, Vector2.Zero);
                    FailIf(s.Rooms.ActiveGroup != rom[0xcc49] || s.RoomId != rom[0xcc4c] ||
                        s.Transitions.NativeRoomUsesFullScreen != (rom[0xcc49] == 5),
                        $"D5 return warp +{visit} room {s.Rooms.ActiveGroup}:{s.RoomId:x2}/{rom[0xcc49]}:{rom[0xcc4c]:x2}.");
                    if (rom[0xcc49] == 0) return;
                }
                throw new InvalidOperationException("CUTSCENE $03 never reloaded the D5 entrance.");
            }
            FailIf(s.Memory.ReadField("wCutsceneState") != rom[0xcc03] || s.Memory.ReadField("wGenericCutscene.cbb3") != step ||
                s.Memory.ReadField("wGenericCutscene.cbb5") != rom[0xcbb5] || s.Memory.ReadField("wMenuDisabled") != rom[0xcc02] ||
                s.Rooms.ActiveGroup != rom[0xcc49] || s.RoomId != rom[0xcc4c] || s.Link.NativeObjectSlotAllocated ||
                s.Entities.EntityAdapters<FlamesOfDestructionTrigger>().Any() || s.Save.HasGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen) ||
                s.Transitions.NativePaletteFadeActive != (rom[0xc4ab] != 0) ||
                rom[0xc4ab] != 0 && s.Transitions.NativePaletteFadeOffset != -unchecked((sbyte)rom[0xc2ff]), where);
            if (step >= 2)
            {
                FailIf(!s.Transitions.NativeRoomUsesFullScreen || s.Hud.Visible || s.Link.Visible ||
                    s.Memory.ReadField("wScrollMode") != rom[0xcd00] ||
                    s.Transitions.WorldToGameplayScreen(Vector2.Zero) != new Vector2(-rom[0xffaa], 0) ||
                    s.Entities.Entities<TwinrovaFlameRoomEntity>().Count != (step < 4 ? 1 : 2) ||
                    s.Entities.Entities<RitesWitch>().Count != (step < 7 ? 0 : 2), where);
                if (step == 3) CheckSeasonsTilePixels(s.Room, rom, 0x47, 0, useRoomMap: true);
                CheckRitesPixels(s, rom, displayedSprites, where);
            }
            if (rom[0xcba0] != 0)
            {
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != nextText, $"{where} expected TX_{nextText:x4}.");
                nextText++;
                s.Dialogue.Close();
                rom[0xcba0] = 0;
            }
            else FailIf(s.Dialogue.IsOpen, $"{where} premature dialogue.");
        }
        throw new InvalidOperationException("CUTSCENE $10 did not reach its return warp.");
    }

    private static void CheckRitesPixels(SeasonsGameplaySession s, FrontendRom rom, int[,] displayedSprites, string where)
    {
        int ColorAt(int address) => (rom.BankByte(2, address) | rom.BankByte(2, address + 1) << 8) & 0x7fff;
        static int Rgb(Color c) => Mathf.RoundToInt(c.R * 31) | Mathf.RoundToInt(c.G * 31) << 5 | Mathf.RoundToInt(c.B * 31) << 10;
        // latch only dirty palettes. The terminal visit clears source masks without uploading colors.
        if (rom[0xffa4] != 0)
        {
            using var image = s.Room.RenderBackground();
            for (int y = 0; y < 144; y += 7)
            for (int x = 40; x < 200; x += 7)
            {
                int map = 0xd800 + y / 8 * 32 + x / 8;
                int flags = rom.BankByte(3, map + 0x400), slot = flags & 7;
                if ((rom[0xffa4] & (1 << slot)) == 0) continue;
                int tile = (sbyte)rom.BankByte(3, map);
                int address = 0x9000 + tile * 16 + ((flags & 0x40) == 0 ? y % 8 : 7 - y % 8) * 2;
                int bit = (flags & 0x20) == 0 ? 7 - x % 8 : x % 8, bank = (flags >> 3) & 1;
                int shade = ((rom.VramByte(bank, address) >> bit) & 1) | (((rom.VramByte(bank, address + 1) >> bit) & 1) << 1);
                int expected = ColorAt(((rom[0xffa6] & (1 << slot)) != 0 ? 0xdf80 : 0xde80) + slot * 8 + shade * 2);
                int actual = Rgb(image.GetPixel(x, y));
                FailIf(actual != expected, $"{where} BG {x},{y} slot {slot} shade {shade} RGB5 {actual:x4}/{expected:x4}.");
            }
        }
        for (int slot = 0; slot < 8; slot++)
        {
            if ((rom[0xffa5] & (1 << slot)) == 0) continue;
            int palette = ((rom[0xffa7] & (1 << slot)) != 0 ? 0xdfc0 : 0xdec0) + slot * 8;
            for (int shade = 1; shade <= 3; shade++) displayedSprites[slot, shade] = ColorAt(palette + shade * 2);
        }
        int page = 0xd240;
        foreach (var actor in s.Entities.Entities<DungeonInteractionVisualEntity>())
        {
            int slot = actor.RenderBasePalette;
            FailIf(!actor.Visible || rom[page + 1] != (actor is RitesWitch ? 0xb4 : 0xb0) ||
                actor.Position != new Vector2(rom[page + 13], rom[page + 11]) ||
                actor.AnimationCounter != rom[page + 32],
                $"{where} actor ${page:x4} at {actor.Position}/{rom[page + 13]},{rom[page + 11]}, " +
                $"animation {actor.AnimationCounter}/{rom[page + 32]}.");
            page += 0x100;
            if ((rom[0xffa5] & (1 << slot)) == 0 && rom[0xc2ef] != 3) continue;
            using var image = actor.CurrentTexture.GetImage();
            for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.A == 0) continue;
                int rgb = Rgb(pixel);
                FailIf(rgb != displayedSprites[slot, 1] && rgb != displayedSprites[slot, 2] && rgb != displayedSprites[slot, 3],
                    $"{where} OBJ {slot} RGB5 {rgb:x4} outside the displayed palette.");
            }
        }
        rom[0xffa4] = rom[0xffa5] = 0;
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveRooms()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            List<string> errors = [];
            StaticObjectState.LoadDungeon(s.Memory, 5);
            foreach (int id in Enumerable.Range(0x84, 0x26).Prepend(0xa7).Distinct())
            {
                int group = id is <= 0x87 or 0x8b or >= 0xa8 ? 6 : 4;
                try
                {
                    s.Entities.ClearRecentEnemyDefeats();
                    s.DebugTravel(group, id);
                    s.Link.WarpTo(new(120, 136));
                    app.Step(4, Vector2.Zero);
                    FailIf(s.Rooms.CurrentDungeonIndex != 5 || s.RoomId != id,
                        $"Expected D5, got dungeon {s.Rooms.CurrentDungeonIndex}, room ${s.RoomId:x2}.");
                }
                catch (Exception ex) { errors.Add($"D5 ${group}:{id:x2} {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault(line => line.Contains("Oracles."))}"); }
            }
            FailIf(errors.Count != 0, string.Join("\n", errors));
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveRewardsRom() => CheckSeasonsDungeonRewardsRom(5, 0xa2, 0x8c);

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveGlovesRom()
    {
        foreach (int lateralOffset in new[] { 0, 12, 13 })
            CheckGloveAlignment(lateralOffset);
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveMagnetHazardRom()
    {
        foreach (byte tile in new byte[] { 0xf3, 0xfd })
        foreach (bool leaving in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.MagnetGloves, 0);
                s.Inventory.EquipA(TreasureId.MagnetGloves);
                StaticObjectState.LoadDungeon(s.Memory, 5);
                s.DebugTravel(4, 0x89);
                s.Link.WarpTo(new(136, 88));
                s.Link.Face(Vector2I.Up);
                app.Step(2, Vector2.Zero);
                // stage a single hazard at either side of the y=$30 boundary in the ball lane.
                s.Room.SetPositionTileAndCollision(new(136, leaving ? 40 : 56), tile, 0, s.AnimationTicks);
                var rom = new BraceletRom(s.Room, new(136, 88), 0, -1, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.LoadDungeon(5);
                rom.InitializeWalkingAnimation();
                rom[0xd009] = 0xff;
                rom[0xcc49] = 4;
                rom[0xcc4c] = 0x89;
                rom[0xcd00] = rom[0xdd00] = 1;
                rom[0xdd01] = 0x29;
                rom[0xdd0b] = 40;
                rom[0xdd0d] = 136;
                rom.Word(0xdd16, 0xcd98);
                // the interaction allocates this item from the room's occupied static record.
                rom[0xcd9c] = 40;
                rom[0xcd9d] = 136;
                int start = s.FrameCounter;
                for (int tick = 0; tick <= 10; tick++)
                {
                    // after nine pulls the center is y=$2a.c0. Coasting carries the +5 probe across $30.
                    bool held = tick < 9;
                    rom.UpdateLinkItems(start + tick + 1, held ? 1 : 0, interactions: true);
                    app.Step(1, Vector2.Zero, held ? ["attack"] : [], tick == 0 ? ["attack"] : []);
                    bool dropped = rom[0xdd00] == 0;
                    var ball = s.Entities.Entities<MagnetBall>().SingleOrDefault();
                    string where = $"Magnet coast ${tile:x2}, leaving={leaving} +{tick}, ball {ball?.Position}/{rom.Word(0xdd0a)/256f}, " +
                        $"slot {s.Memory.ReadWramByte(0xdd00)}/{rom[0xdd00]}, saved {s.Memory.ReadWramByte(0xcd9c)}/{rom[0xcd9c]}.";
                    FailIf(dropped != (!leaving && tick >= 9) || dropped != (ball == null) ||
                        dropped == MagnetBall.SlotOccupied(s.Memory) || s.Memory.ReadWramByte(0xcd9c) != rom[0xcd9c] ||
                        s.Memory.ReadWramByte(0xcd9d) != rom[0xcd9d] || !dropped && ball!.Position.Y != rom[0xdd0b], where);
                    var effect = tile == 0xfd ? (Node2D?)s.Entities.Entities<SplashEffect>().SingleOrDefault() :
                        s.Entities.Entities<FallingDownHoleEffect>().SingleOrDefault();
                    FailIf(dropped != (effect != null) || dropped && (rom[0xd241] != (tile == 0xfd ? 3 : 15) ||
                        effect!.Position != new Vector2(rom[0xd24d], rom[0xd24b])),
                        $"{where} effect {effect?.Position} vs ${rom[0xd241]:x2} at {rom[0xd24d]},{rom[0xd24b]}.");
                }
                s.DebugTravel(4, 0x8d);
                s.DebugTravel(4, 0x89);
                app.Step(3, Vector2.Zero);
                FailIf(s.Entities.Entities<MagnetBall>().Single().Position != new Vector2(rom[0xcd9d], rom[0xcd9c]),
                    $"Magnet ball re-entry after ${tile:x2}, leaving={leaving}.");
            }
            finally { root.Free(); }
        }
    }

    private void CheckGloveAlignment(int lateralOffset)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            StaticObjectState.LoadDungeon(s.Memory, 5);
            s.DebugTravel(4, 0x89);
            s.Link.WarpTo(new(0x58, 0x38));
            app.Step(12, Vector2.Up);
            app.Step(2, Vector2.Zero);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(45, Vector2.Zero);
            FailIf(!s.Inventory.HasTreasure(TreasureId.MagnetGloves) || !s.Save.HasRoomFlag(4, 0x89, 0x20),
                $"$4:89 gloves chest: {s.Link.Position}, TX_{s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
            app.Step(30, Vector2.Zero);
            s.Inventory.EquipA(TreasureId.MagnetGloves);
            s.Inventory.GiveTreasure(TreasureId.Feather, 1);
            s.Inventory.EquipB(TreasureId.Feather);
            s.Link.WarpTo(new(0x88 + lateralOffset, 0x58));
            s.Link.Face(Vector2I.Up);
            app.Step(2, Vector2.Zero);
            var ball = s.Entities.Entities<MagnetBall>().Single();
            Vector2 start = ball.Position;
            var native = new BraceletRom(s.Room, s.Link.PrecisePosition, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.LoadDungeon(5);
            native.InitializeWalkingAnimation();
            native[0xd009] = 0xff;
            native[0xcc49] = 4;
            native[0xcc4c] = 0x89;
            native[0xcd00] = 1;
            // dungeon5StaticObjects entry 3 binds $dd to the ball at $4:89.
            native[0xdd00] = 1;
            native[0xdd01] = 0x29;
            native[0xdd0b] = 0x28;
            native[0xdd0d] = 0x88;
            native.Word(0xdd16, 0xcd98);
            for (int tick = 0; tick <= 21; tick++)
            {
                bool held = tick is < 16 or 18 or 19;
                // pressing B while holding A is refused, pressing B on release jumps immediately.
                bool feather = tick is 12 or 20;
                native.UpdateLinkItems(s.FrameCounter + 1, (held ? 1 : 0) | (feather ? 2 : 0));
                app.Step(1, Vector2.Zero, feather ? (held ? ["attack", "item"] : ["item"]) : held ? ["attack"] : [],
                    feather ? ["item"] : tick is 0 or 18 ? ["attack"] : []);
                FailIf(s.Link.TopDownAirZ != (sbyte)native[0xd00f] || (tick >= 20) != (s.Link.TopDownAirZ < 0),
                    $"Gloves tick {tick}, Feather Z {s.Link.TopDownAirZ}/{(sbyte)native[0xd00f]}.");
                if (tick == 5)
                {
                    using Image body = s.Link.CurrentWalkBodyFrame.Texture.GetImage();
                    // specialObject00GfxPointers[$78], spr_link+$1040, standard palette 0.
                    FailIf(s.Memory.ReadWramByte(0xd034) != 0x24 || OracleGraphicsCache.PixelHash(body) != 0x0b5a530460947c77UL,
                        "Magnet gloves did not present the stationary upward WALK frame.");
                }
                FailIf(native.Word(0xdd0a) != s.Memory.ReadWramByte(0xdd0a) + ball.Position.Y * 256 ||
                    native.Word(0xdd0c) != s.Memory.ReadWramByte(0xdd0c) + ball.Position.X * 256 ||
                    native[0xdd33] != s.Memory.ReadWramByte(0xdd33) || native[0xcd9c] != s.Memory.ReadWramByte(0xcd9c),
                    $"Magnet ball tick {tick}: {ball.Position}/({native[0xdd0d]}, {native[0xdd0b]}), " +
                    $"momentum {s.Memory.ReadWramByte(0xdd33)}/{native[0xdd33]}, saved Y {s.Memory.ReadWramByte(0xcd9c)}/{native[0xcd9c]}.");
                if (held)
                    foreach (int offset in new[] { 0, 1, 4, 11, 13, 0x17, 0x1a, 0x1b, 0x1c, 0x1d, 0x20, 0x21, 0x30 })
                        FailIf(native[0xd600 + offset] != s.Memory.ReadWramByte(0xd600 + offset),
                            $"Gloves tick {tick}, child ${offset:x2}: {s.Memory.ReadWramByte(0xd600 + offset)}/{native[0xd600 + offset]}.");
                FailIf(native[0xcc79] != s.Memory.ReadField("wMagnetGloveState") ||
                    native.ReadNativeByte(0xc6b2) != s.Inventory.MagnetGlovePolarity ||
                    native[0xd201] != s.Memory.ReadWramByte(0xd201) || held != s.Link.UsingMagnet,
                    $"Gloves tick {tick}, state {s.Memory.ReadField("wMagnetGloveState")}/{native[0xcc79]}, " +
                    $"polarity {s.Inventory.MagnetGlovePolarity}/{native.ReadNativeByte(0xc6b2)}, item {s.Memory.ReadWramByte(0xd201)}/{native[0xd201]}.");
            }
            FailIf(start != new Vector2(0x88, 0x28) || (ball.Position.Y > start.Y) != (lateralOffset <= 12),
                $"Glove alignment {lateralOffset}px, got {start} to {ball.Position}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveChests()
    {
        foreach (bool wrongOrder in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.Sword, 2);
                s.Inventory.EquipA(TreasureId.Sword);
                s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                s.DebugTravel(4, 0x91);
                s.Link.WarpTo(new(120, 136));
                app.Step(4, Vector2.Zero);
                var statues = s.Entities.Entities<ArmosCharacter>().ToArray();
                FailIf(statues.Length != 4 || s.Entities.RoomEnemyCount != 4,
                    $"$4:91 expected four Armos, got {statues.Length}, room count {s.Entities.RoomEnemyCount}.");
                byte[] order = statues.Select(x => (byte)s.Room.GetPackedPosition(x.Position)).Reverse().ToArray();
                foreach (var statue in statues.Reverse())
                {
                    s.Link.WarpTo(statue.Position + new Vector2(0, 20));
                    app.Step(64, Vector2.Zero);
                    for (int swing = 0; swing < 6 && !statue.IsDead; swing++)
                    {
                        s.Inventory.RefillHealth();
                        s.Link.WarpTo(statue.Position.Floor() + new Vector2(0, 19));
                        s.Link.Face(Vector2I.Up);
                        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                        app.Step(34, Vector2.Zero);
                    }
                    FailIf(!statue.IsDead, $"Armos at {statue.Position} state {statue.State}, HP {statue.Health}.");
                }
                app.Step(90, Vector2.Zero);
                FailIf(order.Where((p,i) => s.Memory.ReadWramByte(0xcfd0+i) != p).Any() || s.Entities.RoomEnemyCount != 0,
                    $"$4:91 kill order {Convert.ToHexString(order)} vs {string.Join(',', Enumerable.Range(0,4).Select(i => s.Memory.ReadWramByte(0xcfd0+i).ToString("x2")))}, count {s.Entities.RoomEnemyCount}.");
                FailIf(order.Any(p => s.Room.Layout[p] != ChestDatabase.ClosedTile), $"$4:91 missing chests at {Convert.ToHexString(order)}.");
                for (int i = 0; i < order.Length; i++)
                {
                    int tile = order[wrongOrder ? 1 : i];
                    s.Link.WarpTo(new((tile & 15) * 16 + 8, (tile & 0xf0) + 24));
                    app.Step(12, Vector2.Up);
                    app.Step(2, Vector2.Zero);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    // the later puzzle slot creates $d040 after the reserved page's visit.
                    if (!wrongOrder)
                    {
                        for (int visit = 0; visit < 3; visit++)
                        {
                            if (visit != 0) app.Step(1, Vector2.Zero);
                            FailIf(s.Memory.ReadWramByte(0xd040) != (visit < 2 ? 1 : 0x81) ||
                                s.Memory.ReadWramByte(0xd044) != (visit == 0 ? 0 : 1) ||
                                s.Memory.ReadWramByte(0xd045) != (visit == 2 ? 1 : 0) ||
                                s.Memory.ReadField("wDisabledObjects") != 0x81,
                                $"$4:91 chest {i} reward visit {visit}, enabled {s.Memory.ReadWramByte(0xd040):x2}, " +
                                $"state {s.Memory.ReadWramByte(0xd044)}/{s.Memory.ReadWramByte(0xd045)}, disabled {s.Memory.ReadField("wDisabledObjects"):x2}.");
                        }
                    }
                    app.Step(wrongOrder ? 45 : 43, Vector2.Zero);
                    if (wrongOrder)
                    {
                        app.Step(20, Vector2.Zero);
                        FailIf(s.Entities.Entities<WhispCharacter>().Count() != 4 || s.Save.HasRoomFlag(4, 0x91, 0x20),
                            "$4:91 wrong order must replace four chests with Whisps.");
                        break;
                    }
                    FailIf(s.Memory.ReadWramByte(0xcfd8) != i + 1 || s.Save.HasRoomFlag(4, 0x91, 0x20) != (i == 3),
                        $"$4:91 chest {i} tile {tile:x2}, opened {s.Memory.ReadField("wcca2"):x2}, flags {s.Save.GetRoomFlags(4, 0x91):x2}, Link {s.Link.Position}, TX_{s.Dialogue.SourceTextId:x4}.");
                    if (s.Dialogue.IsOpen) s.Dialogue.Close();
                    app.Step(35, Vector2.Zero);
                }
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private async System.Threading.Tasks.Task ValidateSeasonsUnicornsCaveSyger()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword, 2);
            s.Inventory.EquipA(TreasureId.Sword);
            s.DebugTravel(4, 0xa2);
            s.Link.WarpTo(new(120, 144));
            const byte cameraY = 48;
            s.Transitions.SetCutsceneCameraOrigin(new(40, cameraY));
            // stage the native body at the spawner's fixed position. Link is at
            // the bottom camera limit during the room's entrance sequence.
            // seasonsFunc_0e_5523 loads BC with the fixed return target, low byte X.
            var bytes = ValidationRom.LoadCleanUs(OracleGame.Seasons);
            FailIf(UnicornsCaveData.Shared.SygerJumpTarget != new Vector2(bytes.Span[0x39527], bytes.Span[0x39528]),
                "Syger jump target differs from LD BC at $0e:5526.");
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Syger);
            native[0xd080] = 1;
            native[0xd081] = SeasonsEnemyId.Syger;
            native[0xd082] = SygerCharacter.Body;
            native[0xd08b] = 88;
            native[0xd08d] = 120;
            native[0xffa8] = cameraY;
            native[0xcd00] = 1;
            native.AdvanceEnemies(0);
            for (int tick = 0; tick < 12 && !s.Entities.Entities<SygerCharacter>().Any(e => e.IsBody && e.Substate == 1); tick++)
                app.Step(1, Vector2.Zero);
            var body = s.Entities.Entities<SygerCharacter>().Single(e => e.IsBody);
            var tail = s.Entities.Entities<SygerCharacter>().Single(e => !e.IsBody);
            var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
            graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
            // spr_syger_1..3, normalized to tile zero.
            foreach (var (page, address) in new[] { (0x80, 0x7810), (0x82, 0x799f), (0x84, 0x7b46) })
                graphics.Call(0x064e, speed: 31, angle: 0x6a, bank: 0, objectPage: page,
                    objectOffset: 0, dataAddress: address, restoresBank: false);
            int drawnZ = int.MaxValue, heldPoseMoves = 0;
            Texture2D? drawn = null;
            Vector2 offset = default;
            body.Draw += () =>
            {
                drawnZ = body.ZHigh;
                drawn = body.CurrentDrawTexture;
                offset = body.Animation.CurrentOffset;
            };
            int impacts = 0;
            for (int tick = 0; tick < 160; tick++)
            {
                var previousTexture = drawn;
                int previousHeight = drawnZ;
                if (tick != 0) app.Step(1, Vector2.Zero);
                native.AdvanceEnemies(tick + 1);
                int z = unchecked((short)native.Word(0xd08e));
                int speed = unchecked((short)native.Word(0xd094));
                FailIf(body.Substate != native[0xd085] || body.ZFixed != z || body.SpeedZ != speed ||
                    body.Counter1 != native[0xd086] || tail.Visible != (native[0xd085] == 2),
                    $"Syger entry +{tick}: state {body.Substate}/{native[0xd085]}, height {body.ZFixed}/{z}, " +
                    $"speed {body.SpeedZ}/{speed}, wait {body.Counter1}/{native[0xd086]}, tail {tail.Visible}.");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                FailIf(drawn == null || drawnZ != (z >> 8), $"Syger entry +{tick} drew height {drawnZ}, ROM {z >> 8}.");
                CompareObjectPixels(OracleGame.Seasons, native, graphics, drawn!, offset, 0xd080, $"Syger entry +{tick}", 0);
                if (drawn == previousTexture && previousHeight != drawnZ) heldPoseMoves++;
                if (z == 0 && native[0xd086] != 89) impacts++;
                if (native[0xd086] == 89) break;
            }
            FailIf(impacts < 2 || !tail.Visible || heldPoseMoves == 0,
                "Syger must redraw a held pose in flight, bounce and expose its tail through the next update.");
            int swings = 0;
            for (int tick = 0; tick < 2400 && body.Health > 0; tick++)
            {
                s.Inventory.RefillHealth();
                if (body.Visible && tail.Visible && tail.ZHigh == 0 && tail.InvincibilityCounter == 0 && tail.Position.Y < 132)
                {
                    s.Link.WarpTo(tail.Position.Floor() + new Vector2(0, 19));
                    s.Link.Face(Vector2I.Up);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    swings++;
                    app.Step(30, Vector2.Zero);
                    s.Link.WarpTo(new(120, 144));
                }
                else app.Step(1, Vector2.Zero);
            }
            FailIf(swings == 0 || body.Health != 0,
                $"Syger HP {body.Health}/{tail.Health}, {swings} swings, {body.State}, {body.Position}, signal {s.Entities.BossEntrySignal}.");
            app.Step(410, Vector2.Zero);
            FailIf(s.Entities.RoomEnemyCount != 0 || !s.Save.HasRoomFlag(4, 0xa2, 0x80) ||
                s.Entities.Entities<MinibossPortal>().Count != 1, "Syger must leave a miniboss portal.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private async System.Threading.Tasks.Task ValidateSeasonsUnicornsCaveBossScrollRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GrantDungeonBossKey(5);
            s.DebugTravel(4, 0x90);
            s.Link.WarpTo(new(120, 40));
            for (int tick = 0; tick < 160 && !s.Scrolling; tick++) app.Step(1, Vector2.Up);
            var slots = s.Entities.EnemySlots;
            const int parentSlot = 6, parent = 0xd680;
            FailIf(!s.Scrolling || s.RoomId != 0x8c || s.Entities.OutgoingEntities<KeeseCharacter>().Count != 4 ||
                slots.At(parentSlot) is not MultipartBossSpawner { NativeState: 0 },
                $"D5 $4:90->$4:8c expected four outgoing Keese and the boss parent in $d680, slots {slots.ReservedCount}.");

            // retain the two drop producers and four Keese while parsing the boss room.
            var rom = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Digdogger);
            rom.LoadDungeon(5);
            for (int i = 0; i < parentSlot; i++)
            {
                int at = 0xd080 + i * 256;
                rom[at] = 1;
                rom[at + 1] = (byte)(i < 2 ? EnemyId.ItemDropProducer : EnemyId.Keese);
                rom[at + 4] = i < 2 ? (byte)1 : (byte)8;
            }
            rom.BeginScroll();
            rom[0xcd02] = rom[0xd008] = ObjectDirection.Up;
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(4, 0x8c));
            var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
            graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
            graphics.Call(0x04e7, bank: 0, accumulator: 0x84);
            // load spr_digdogger_1 through _3 contiguously, normalized to tile zero.
            foreach (var (page, bank, address) in new[] { (0x80, 0xeb, 0x5f14), (0x82, 0xab, 0x60ab), (0x84, 0xeb, 0x625c) })
                graphics.Call(0x064e, speed: 31, angle: bank, bank: 0, objectPage: page,
                    objectOffset: 0, dataAddress: address, restoresBank: false);

            int frames = s.Transitions.ScrollTotalFrames;
            int start = s.Save.ReadField("wPlaytimeCounter");
            bool enteredView = false;
            for (int tick = 1; tick <= frames + 2; tick++)
            {
                if (tick == frames + 1)
                {
                    rom.FinishScroll();
                    rom[0xcd00] = 1;
                }
                app.Step(1, Vector2.Up);
                rom.AdvanceEnemies(start + tick);
                string where = $"Digdogger $4:8c tick {tick}/{frames}";
                var spawner = slots.At(parentSlot) as MultipartBossSpawner;
                FailIf((spawner != null) != (rom[parent] != 0) || s.Entities.RoomEnemyCount != 1,
                    $"{where}: parent {spawner?.NativeState}/{rom[parent]}, count {s.Entities.RoomEnemyCount}.");
                if (spawner != null)
                {
                    FailIf(rom[parent + 1] != SeasonsEnemyId.Digdogger || spawner.NativeState != rom[parent + 4] ||
                        !spawner.Visible || (rom[parent + 0x1a] & 0x80) == 0 ||
                        spawner.Position != new Vector2(rom[parent + 13], rom[parent + 11]) ||
                        spawner.TransitionDrawOffset != root._scene.RoomView.TransitionDrawOffsets.Incoming,
                        $"{where}: parent state {spawner.NativeState}/{rom[parent+4]}, visible {spawner.Visible}/{rom[parent+0x1a]:x2}, " +
                        $"XY {spawner.Position}/({rom[parent+13]}, {rom[parent+11]}), offset {spawner.TransitionDrawOffset}.");
                    if (s.Scrolling && s.Entities.ToScreen(spawner.Position + spawner.TransitionDrawOffset).Y >= 0)
                        enteredView = true;
                    if (tick == 1)
                    {
                        var frame = spawner.InitialFrame!.Value;
                        CompareObjectPixels(OracleGame.Seasons, rom, graphics, frame.Texture, frame.Offset, parent, where, tileBase: 0);
                    }
                }
                if (tick <= frames)
                {
                    FailIf(s.Entities.Entities<DigdoggerCharacter>().Count != 0, $"{where}: premature child allocation.");
                    continue;
                }
                for (int i = 0; i < 2; i++)
                {
                    int at = 0xd080 + i * 256;
                    var child = slots.At(i)?.PresentationNode as DigdoggerCharacter;
                    FailIf(child == null || child.Kind != rom[at + 2] || child.State != rom[at + 4] ||
                        child.Visible != ((rom[at + 0x1a] & 0x80) != 0) ||
                        child.Position != new Vector2(rom[at + 13], rom[at + 11]) || child.ZHigh != (sbyte)rom[at + 15],
                        $"{where}: child {i} kind {child?.Kind}/{rom[at+2]}, state {child?.State}/{rom[at+4]}, visible {child?.Visible}/{rom[at+0x1a]:x2}.");
                    if (child!.Visible)
                        CompareObjectPixels(OracleGame.Seasons, rom, graphics, child.CurrentDrawTexture,
                            child.Animation.CurrentOffset, at, where, tileBase: 0);
                }
            }
            FailIf(!enteredView || slots.IsReserved(parentSlot), "Digdogger must scroll into view and yield its slot to the encounter.");
            await CheckDigdoggerJumps(root, app, rom, graphics);
        }
        finally { root.Free(); }
    }

    private async System.Threading.Tasks.Task CheckDigdoggerJumps(FrontendValidationRoot root,
        ApplicationValidationFixture app, BraceletRom rom, LinkCollisionRom graphics)
    {
        var s = root._seasonsGameplay!;
        var eye = s.Entities.Entities<DigdoggerCharacter>().Single(e => e.Kind == DigdoggerCharacter.Eye);
        const int at = 0xd180;
        // acknowledge the external shutter and hold a fixed target in both runs.
        s.Link.WarpTo(new(72, 88));
        s.Link.BeginCutsceneControl();
        s.Transitions.ResetCamera();
        s.Memory.SetField("wcc93", 0);
        rom.SetNativeByte(0xccad, 0);
        rom[0xd00b] = rom[0xffae] = 88;
        rom[0xd00d] = rom[0xffaf] = 72;
        rom.SeedNativeCamera(new(0, 24));
        s.Entities.Random.RestoreState(s.Entities.Random.CaptureState() with { Rng1 = 1, Rng2 = 0 });
        rom[0xff94] = 1;
        rom[0xff95] = 0;
        int firstFrame = s.Entities.FrameCounter;
        int drawnZ = int.MaxValue, jumps = 0, drops = 0;
        void CaptureDraw() => drawnZ = eye.ZHigh;
        eye.Draw += CaptureDraw;
        var poses = new HashSet<(int, int, int)>();
        try
        {
            for (int tick = 1; tick <= 850; tick++)
            {
                s.Entities.DisableLinkCollisionsAndMenu();
                int previous = rom[at + 4];
                app.Step(1, Vector2.Zero);
                rom.AdvanceEnemies(firstFrame + tick);
                int state = rom[at + 4], visible = rom[at + 0x1a];
                string where = $"Digdogger tick {tick} state {eye.State}/{state} XY {eye.Position}/{rom[at+13]},{rom[at+11]} " +
                    $"Z {eye.ZFixed}/{unchecked((short)rom.Word(at+14))}, timer {eye.Animation.RemainingUpdates}/{rom[at+0x20]}, flags {visible:x2}.";
                FailIf(eye.State != state || eye.ZFixed != unchecked((short)rom.Word(at + 14)) ||
                    eye.Position.Floor() != new Vector2(rom[at + 13], rom[at + 11]) ||
                    eye.ZIndex != ObjectDrawPriority.FromVisible(visible) ||
                    eye.Animation.RemainingUpdates != rom[at + 0x20] || eye.AnimationParameter != rom[at + 0x21] ||
                    eye.Visible != ((visible & 0x80) != 0), where);
                if (eye.Visible && poses.Add((eye.AnimationIndex, eye.AnimationFrame, rom.Word(at + 0x1e))))
                    CompareObjectPixels(OracleGame.Seasons, rom, graphics, eye.CurrentDrawTexture, eye.Animation.CurrentOffset, at, where, 0);
                // let Godot flush cached draw commands without forcing a redraw from the test.
                if (eye.Visible && (state != previous || eye.ZHigh != drawnZ && (jumps == 1 || state == 15)))
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    FailIf(drawnZ != unchecked((sbyte)rom[at + 15]), $"{where} Godot last drew height {drawnZ}.");
                }
                if (previous == 10 && state == 11) jumps++;
                if (previous == 15 && state == 9) drops++;
                if (drops != 0 && state == 10) break;
            }
            FailIf(jumps != 6 || drops != 1, $"Expected six hops and one dive, got {jumps} and {drops}.");
        }
        finally { eye.Draw -= CaptureDraw; }
    }

    [Godot.IgnoreMember]
    private async System.Threading.Tasks.Task ValidateSeasonsUnicornsCaveBoss()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.MagnetGloves, 0);
            s.Inventory.EquipA(TreasureId.MagnetGloves);
            s.Inventory.GrantDungeonBossKey(5);
            for (int i = 0; i < 4; i++) s.Inventory.GiveTreasure(TreasureId.Essence, i);
            s.DebugTravel(4, 0x90);
            s.Link.WarpTo(new(120, 40));
            for (int tick = 0; tick < 160 && s.RoomId == 0x90; tick++) app.Step(1, Vector2.Up);
            FailIf(s.RoomId != 0x8c, $"D5 boss door blocked at {s.Link.Position}.");
            for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Up);
            app.Step(26, Vector2.Up);
            var eye = s.Entities.Entities<DigdoggerCharacter>().Single(e => e.Kind == DigdoggerCharacter.Eye);
            var ball = s.Entities.Entities<DigdoggerCharacter>().Single(e => e.Kind == DigdoggerCharacter.Ball);
            int drawnBall = int.MaxValue, drawnMini = int.MaxValue;
            bool ballMoved = false, miniMoved = false;
            DigdoggerCharacter? firstMini = null;
            ball.Draw += () => drawnBall = ball.ZHigh;
            int splits = 0;
            bool held = false;
            for (int tick = 0; tick < 5000 && !eye.IsDead && eye.State < 20; tick++)
            {
                s.Inventory.RefillHealth();
                var minis = s.Entities.Entities<DigdoggerCharacter>().Where(e => e.Kind == 0 && e.Health > 0).ToArray();
                if (firstMini == null && minis.Length > 0)
                {
                    firstMini = minis[0];
                    firstMini.Draw += () => drawnMini = firstMini.ZHigh;
                }
                if ((!ballMoved && ball.State == 9) || (!miniMoved && firstMini is { State: 8 }))
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (ball.State == 9 && ball.ZHigh != -24)
                    {
                        FailIf(drawnBall != ball.ZHigh, $"Spike ball drawn at {drawnBall}, expected {ball.ZHigh}.");
                        ballMoved = true;
                    }
                    if (firstMini is { State: 8, ZHigh: < 0 })
                    {
                        FailIf(drawnMini != firstMini.ZHigh, $"Mini Digdogger drawn at {drawnMini}, expected {firstMini.ZHigh}.");
                        miniMoved = true;
                    }
                }
                if (minis.Length == 6) splits++;
                if (ball.IsDead) break;
                var target = minis.Length > 0 ? minis.MinBy(e => e.Position.DistanceSquaredTo(ball.Position))! : eye;
                var ray = (target.Position - ball.Position).Normalized();
                if (tick % 6 == 0)
                    s.Link.WarpTo((target.Position + ray * 45).Clamp(new Vector2(24, 24), new Vector2(216, 152)));
                bool press = s.Inventory.MagnetGlovePolarity != 0 || !held;
                app.Step(1, Vector2.Zero, press ? ["attack"] : [], press && !held ? ["attack"] : []);
                held = press;
            }
            FailIf(!ballMoved || !miniMoved, "The released spike ball and first mini must both change draw height.");
            FailIf(splits == 0 || !ball.IsDead, $"Digdogger state {eye.State} at {eye.Position}, ball {ball.State} at {ball.Position}, " +
                $"signal {s.Entities.BossEntrySignal}, splits {splits}, magnet {s.Memory.ReadField("wMagnetGloveState")}.");
            s.Link.WarpTo(new(56, 88));
            app.Step(420, Vector2.Zero);
            FailIf(s.Entities.RoomEnemyCount != 0 || !s.Save.HasRoomFlag(4, 0x8c, 0x80) ||
                s.Entities.Entities<GroundTreasurePickup>().Count != 1, "Digdogger must leave a heart.");
            s.Link.WarpTo(new(120, 100));
            app.Step(16, Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(4, 0x8c, 0x20), "D5 heart was not collected.");
            if (s.Dialogue.IsOpen) s.Dialogue.Close();
            app.Step(120, Vector2.Zero);
            for (int tick = 0; tick < 350 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Up);
            FailIf(s.RoomId != 0x88 || s.Dialogue.SourceTextId != 0x0012 || s.Inventory.Essences != 0x1f,
                $"D5 essence from boss failed at {s.RoomId:x2} {s.Link.Position}, TX_{s.Dialogue.SourceTextId:x4}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveIronMaskRom()
    {
        foreach (var (release, touchDuringFlicker) in new[] { (false, false), (true, false), (true, true) })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.MagnetGloves, 0);
                s.Inventory.EquipA(TreasureId.MagnetGloves);
                s.DebugTravel(4, 0x9f);
                // isolate the first placed Iron Mask so the next slot is free for its mask.
                var slots = s.Entities.EnemySlots;
                foreach (var (entity, index) in slots.OccupiedSlots().ToArray())
                {
                    if (index == 0) continue;
                    SomariaPrivate<List<IRoomEntity>>(s.Entities, "_activeEntities").Remove(entity);
                    slots.Release(entity);
                    entity.Node.Free();
                }
                var body = (IronMaskCharacter)slots.Resolve(0)!.Node;
                FailIf(body.Position != new Vector2(24, 88), "$4:9f missing first Iron Mask at $58/$18.");
                s.Link.WarpTo(new(56, 88));
                s.Link.Face(Vector2I.Left);
                const int parent = 0xd080, child = 0xd180, ironMask = 0x1c;
                var rom = SharedNativeEnemyReference(s.Rooms, s.Link, ironMask);
                rom[0xcbca] = 0;
                rom[0xd008] = 3;
                rom[0xd009] = 0xff;
                rom.InitializeWalkingAnimation();
                rom.LoadDungeon(5);
                rom[0xcd00] = rom[0xcdd1] = rom[parent] = 1;
                rom[parent + 1] = ironMask;
                rom[parent + 11] = 88;
                rom[parent + 13] = 24;
                s.Entities.Random.RestoreState(s.Entities.Random.CaptureState() with { Rng1 = 1, Rng2 = 0 });
                rom[0xff94] = 1;
                rom[0xff95] = 0;
                s.Sound.AttachPlayRequestAudit();
                s.Sound.ClearPlayRequestAudit();
                rom.ClearSounds();
                // native OBJ palette and spr_ironmask sheet at tile zero
                var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
                graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
                graphics.Call(0x064e, speed: 31, angle: 0xea, bank: 0, objectPage: 0x80,
                    objectOffset: 0, dataAddress: 0x630e, restoresBank: false);
                int health = s.Inventory.HealthQuarters, hit = 0, gone = 0;
                bool spawned = false;
                const int releaseTick = 68;
                for (int tick = 1; tick <= 110; tick++)
                {
                    if (touchDuringFlicker && tick == releaseTick)
                    {
                        // stage contact on the first invisible frame after letting go
                        s.Link.WarpTo(new(42, 88));
                        rom.Word(0xd00c, 42 * 256);
                    }
                    bool held = tick >= 3 && (!release || tick < releaseTick);
                    int frame = s.FrameCounter + 1;
                    rom.UpdateCombatFrame(frame, held ? 1 : 0);
                    app.Step(1, Vector2.Zero, held ? ["attack"] : [], tick == 3 ? ["attack"] : []);
                    var mask = slots.Resolve(1)?.Node as IronMaskCharacter;
                    string at = $"$4:9f Iron Mask release={release}, flicker={touchDuringFlicker}, tick {tick}";
                    FailIf(body.State != rom[parent + 4] || (mask != null) != (rom[child] != 0),
                        $"{at}: body {body.State}/{rom[parent + 4]} at {body.Position}/({rom[parent+13]}, {rom[parent+11]}), " +
                        $"mask {mask?.State}/{rom[child+4]}, gloves {s.Memory.ReadField("wMagnetGloveState")}/{rom[0xcc79]}.");
                    if (mask != null)
                    {
                        spawned = true;
                        FailIf(mask.State != rom[child + 4] || mask.CollisionMode != rom[child + 0x25] ||
                            mask.Position != new Vector2(rom.Word(child + 12), rom.Word(child + 10)) / 256 ||
                            mask.Visible != ((rom[child + 0x1a] & 0x80) != 0) ||
                            mask.NativeHitPending != (rom[child + 0x2a] == ObjectCollisionFlags.JustHit),
                            $"{at}: mask {mask.State}/{rom[child+4]}, XY {mask.Position}/({rom[child+13]}, {rom[child+11]}), " +
                            $"visible {mask.Visible}/{rom[child+0x1a]:x2}, mode {mask.CollisionMode}/{rom[child+0x25]}, hit {mask.NativeHitPending}/{rom[child+0x2a]}.");
                        if (mask.Visible)
                            CompareObjectPixels(OracleGame.Seasons, rom, graphics, mask.CurrentDrawTexture,
                                mask.Animation.CurrentOffset, child, at, tileBase: 0);
                        if (rom[child + 0x2a] == ObjectCollisionFlags.JustHit) hit = tick;
                    }
                    else if (spawned && gone == 0) gone = tick;
                    FailIf(s.Link.NativeContactSignal != (rom[0xd02a] != 0) || tick == hit &&
                        (s.Link.NativeContactMask != rom[0xd02a] || s.Link.NativeKnockbackAngle != rom[0xd02c]) ||
                        s.Link.PendingContactDamageRaw != 0 || rom[0xd025] != 0 || s.Inventory.HealthQuarters != health ||
                        rom[0xc6a2] != health || s.Link.KnockbackFrames != 0 || rom[0xd02d] != 0 ||
                        s.Link.InvincibilityFrames != 0 || rom[0xd02b] != 0 ||
                        s.Sound.PlayRequestsFor(SoundId.SndDamageLink) != 0 || rom.Sounds.Contains(SoundId.SndDamageLink),
                        $"{at}: contact {s.Link.NativeContactMask}/{rom[0xd02a]}, damage {s.Link.PendingContactDamageRaw}/{rom[0xd025]}, " +
                        $"HP {s.Inventory.HealthQuarters}/{rom[0xc6a2]}, protection {s.Link.InvincibilityFrames}/{rom[0xd02b]}.");
                    if (gone != 0 && tick > gone) break;
                }
                FailIf(gone == 0 || (release && !touchDuringFlicker ? hit != 0 : hit == 0 || gone != hit + 1) ||
                    touchDuringFlicker && hit != releaseTick,
                    $"$4:9f release={release}, mask contact {hit}, deletion {gone}.");
                if (release) continue;

                // the exposed enemy still deals normal damage on the next Link update.
                s.Link.WarpTo(new(24, 88));
                rom.Word(0xd00c, 24 * 256);
                for (int visit = 0; visit < 2; visit++)
                {
                    rom.UpdateCombatFrame(s.FrameCounter + 1, 0);
                    app.Step(1, Vector2.Zero);
                    FailIf(s.Link.PendingContactDamageRaw != (sbyte)rom[0xd025] ||
                        s.Inventory.HealthQuarters != rom[0xc6a2] || (visit == 0) != (s.Inventory.HealthQuarters == health) ||
                        s.Sound.PlayRequestsFor(SoundId.SndDamageLink) != 1 || !rom.Sounds.Contains(SoundId.SndDamageLink),
                        $"$4:9f exposed enemy visit {visit}: body {body.Position}/({rom[parent+13]}, {rom[parent+11]}), " +
                        $"damage {s.Link.PendingContactDamageRaw}/{(sbyte)rom[0xd025]}, HP {s.Inventory.HealthQuarters}/{rom[0xc6a2]}.");
                }
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveMagunesuScrollRom()
    {
        // the second slot starts at $53 or $43, just inside or outside the dodge radius.
        CheckMagunesuScroll(0x06, dodge: true);
        CheckMagunesuScroll(0x01, dodge: false);
    }

    private void CheckMagunesuScroll(byte rng1, bool dodge)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            const int count = 4, firstSlot = 4;
            s.DebugTravel(4, 0x94);
            s.Link.WarpTo(new(228, 88));
            app.StepLogicalUpdates(2, Vector2.Zero);
            var seed = s.Random.CaptureState() with { Rng1 = rng1, Rng2 = 0x0d };
            s.Random.RestoreState(seed);
            for (int tick = 0; tick < 40 && !s.Scrolling; tick++)
                app.StepLogicalUpdates(1, Vector2.Right);
            var slots = s.Entities.EnemySlots;
            FailIf(!s.Scrolling || s.RoomId != 0x95 ||
                slots.OccupiedSlots().Count(pair => pair.Entity is WallFlameShooter && s.Entities.IsOutgoingEntity(pair.Entity)) != firstSlot ||
                s.Entities.Entities<MagunesuCharacter>().Count != count,
                $"Expected $4:94->$4:95 with four outgoing flame shooters at {s.Link.Position}, room {s.RoomId:x2}, mode {s.Memory.ReadField("wScrollMode")}, slots {slots.ReservedCount}.");

            // keep the four initialized outgoing $5c slots occupied during native placement.
            var rom = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Magunesu);
            for (int i = 0; i < firstSlot; i++)
            {
                int at = 0xd080 + i * 256;
                rom[at] = 1;
                rom[at + 1] = 0x5c;
                rom[at + 4] = 8;
            }
            rom.BeginScroll();
            rom[0xcd02] = rom[0xd008] = ObjectDirection.Right;
            rom.SetNativeByte(s.Memory.FieldAddress("wDungeonIndex"), 5);
            rom[0xff94] = seed.Rng1;
            rom[0xff95] = seed.Rng2;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(4, 0x95));
            var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
            graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
            // spr_magunesu at tile zero
            graphics.Call(0x064e, speed: 31, angle: 0xea, bank: 0, objectPage: 0x80,
                objectOffset: 0, dataAddress: 0x6a1f, restoresBank: false);
            int frames = s.Transitions.ScrollTotalFrames;
            int start = s.Save.ReadField("wPlaytimeCounter");
            FailIf(s.Entities.Entities<MagunesuCharacter>().Any(actor => actor.Visible || !actor.InitializationPending) ||
                s.Random.CurrentBytes != (rom[0xff94], rom[0xff95]) || s.Random.Calls - seed.Calls != rom.RandomCalls,
                $"$4:95 before first pass, RNG {s.Random.CurrentBytes}/{rom[0xff94]:x2},{rom[0xff95]:x2}, calls {s.Random.Calls-seed.Calls}/{rom.RandomCalls}, frame {start}, scroll {s.Transitions.ScrollFrames}.");
            for (int tick = 1; tick <= frames + 2; tick++)
            {
                if (tick == frames + 1)
                {
                    FailIf(s.Scrolling || slots.ReservedCount != count, "$4:95 did not release outgoing slots at scroll cleanup.");
                    rom.FinishScroll();
                    rom[0xcd00] = 1;
                    // right edge clamp at 234, then 40 steps of 3/8 px into the next room.
                    FailIf(s.Link.Position != new Vector2(9, 88), $"$4:95 unexpected arrival {s.Link.Position}.");
                    rom.Word(0xd00c, 9 * 256);
                    rom.Word(0xd00a, 88 * 256);
                    rom.PublishEnemyTarget();
                }
                app.StepLogicalUpdates(1, Vector2.Zero);
                rom.AdvanceEnemies(start + tick);
                for (int i = firstSlot; i < firstSlot + count; i++)
                {
                    int at = 0xd080 + i * 256;
                    var actor = (MagunesuCharacter)slots.Resolve(i)!.Node;
                    int state = actor.State;
                    int wait = actor.Wait;
                    int? height = ((ITerrainShadowSource)actor).TerrainShadowZHigh;
                    string where = $"$4:95 Magunesu seed {rng1:x2}, slot {i}, tick {tick}/{frames}";
                    if (tick == frames + 1 && i == firstSlot + 1)
                        FailIf((rom[at + 4] == 0x0e) != dodge, $"{where}: expected dodge={dodge}.");
                    FailIf(rom[at + 1] != SeasonsEnemyId.Magunesu || state != rom[at + 4] ||
                        wait != rom[at + 6] || height != (sbyte)rom[at + 15] ||
                        actor.Health != rom[at + 0x29] || actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) ||
                        actor.Position != new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256,
                        $"{where}: state {state}/{rom[at+4]}, wait {wait}/{rom[at+6]}, height {height}/{(sbyte)rom[at+15]}, " +
                        $"XY {actor.Position}/({rom[at+13]}, {rom[at+11]}), HP {actor.Health}/{rom[at+0x29]}, visible {actor.Visible}/{rom[at+0x1a]:x2}.");
                    if (tick == 1) CompareObjectPixels(OracleGame.Seasons, rom, graphics, actor.CurrentDrawTexture,
                        actor.Animation.CurrentOffset, at, where, tileBase: 0);
                }
                FailIf(s.Random.CurrentBytes != (rom[0xff94], rom[0xff95]) || s.Random.Calls - seed.Calls != rom.RandomCalls,
                    $"$4:95 tick {tick} RNG {s.Random.CurrentBytes}/{rom[0xff94]:x2},{rom[0xff95]:x2}, calls {s.Random.Calls-seed.Calls}/{rom.RandomCalls}.");
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveDragonScrollRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var data = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
            foreach (byte seed in new byte[] { 1, 0x60 })
            {
                // enter the lower passage with the outgoing Thwomps still in their slots.
                s.DebugTravel(6, 0x85);
                s.Link.WarpTo(new(10, 137));
                app.Step(2, Vector2.Zero);
                s.Link.Face(Vector2I.Left);
                var rom = new BraceletRom(s.Room, new(10, 137), ObjectDirection.Left, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom[0xcc49] = 6;
                rom[0xcc4c] = 0x85;
                rom[0xcd00] = 1;
                rom.ParseObjectAddress(data.Root(4, 0x85));
                for (int tick = 0; tick < 40 && !s.Scrolling; tick++) app.Step(1, Vector2.Left);
                FailIf(!s.Scrolling || s.RoomId != 0x84 || s.Entities.OutgoingEntities<ThwompCharacter>().Count != 2,
                    $"Expected $6:85->$6:84 scroll at {s.Link.Position}, room ${s.RoomId:x2}, mode {s.Memory.ReadField("wScrollMode")}, " +
                    $"outgoing Thwomps {s.Entities.OutgoingEntities<ThwompCharacter>().Count}, input gates {s.DisabledObjects:x2}, walls {s.Link.World.GetAdjacentWallsBitset(s.Link.Position):x2}.");
                rom.BeginScroll();
                rom.CopyRoom(s.Room);
                rom[0xcc4c] = 0x84;
                rom.ParseObjectAddress(data.Root(4, 0x84));
                int frames = s.Transitions.ScrollTotalFrames;
                for (int tick = 1; tick <= frames; tick++)
                {
                    app.Step(1, Vector2.Zero);
                    rom.AdvanceParts();
                    CompareParts(tick);
                }
                FailIf(s.Scrolling || s.Entities.Entities<DungeonFire>().Count != 4,
                    "Expected four hidden dragon heads after the $6:84 scroll.");
                rom.FinishScroll();
                rom[0xcd00] = 1;
                // the floor holds Link 17px below $77. Only $87 targets him.
                // seed $01 fires on the first normal update and $60 refuses.
                rom[0xffaf] = 234;
                rom[0xffae] = 137;
                rom[0xff94] = seed;
                rom[0xff95] = 0;
                s.Random.RestoreState(s.Random.CaptureState() with { Rng1 = seed, Rng2 = 0 });
                for (int normal = 1; normal <= 2; normal++)
                {
                    app.Step(1, Vector2.Zero);
                    rom.AdvanceParts();
                    CompareParts(frames + normal);
                    FailIf(s.Random.CurrentBytes != (rom[0xff94], rom[0xff95]) ||
                        s.Entities.Entities<DungeonFire>().Count(fire => fire.Visible) != (seed == 1 ? 1 : 0),
                        $"Dragon heads first shots ${seed:x2}, normal {normal}, RNG {s.Random.CurrentBytes}/{rom[0xff94]:x2},{rom[0xff95]:x2}.");
                }

                void CompareParts(int tick)
                {
                    for (int slot = 0; slot < 6; slot++)
                    {
                        int at = 0xd0c0 + slot * 256;
                        var fire = s.Entities.PartSlots.Resolve(slot) as DungeonFire;
                        FailIf((fire is null) != (rom[at] == 0) || fire != null &&
                            (rom[at + 1] != 0x24 || fire.State != rom[at + 4] || fire.Counter != rom[at + 6] ||
                            fire.Position != new Vector2(rom[at + 13], rom[at + 11]) ||
                            fire.Visible != ((rom[at + 0x1a] & 0x80) != 0)),
                            $"$6:84 PART ${at:x4} tick {tick}, state {fire?.State}/{rom[at + 4]}, " +
                            $"counter {fire?.Counter}/{rom[at + 6]}, visible {fire?.Visible}/{rom[at + 0x1a]:x2}, " +
                            $"position {fire?.Position}/({rom[at + 13]}, {rom[at + 11]}).");
                    }
                }
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveKeys()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0xa7);
            s.Link.WarpTo(new(120, 136));
            // dungeonStuff state 0 consumes the whiteout entrance bit
            s.Memory.SetField("wScrollMode", 2);
            app.Step(1, Vector2.Zero);
            s.Memory.SetField("wScrollMode", 1);
            FailIf(!StaticObjectState.InRoom(s.Memory, 0x9a).Any(record => record.Id == SeasonsInteractionId.FallingMagnetBall),
                "D5 entrance did not initialize the falling magnet ball.");
            for (int tick = 0; tick < 180 && s.RoomId == 0xa7; tick++)
            {
                if (s.Dialogue.IsOpen) s.Dialogue.Close();
                app.Step(1, Vector2.Up);
            }
            FailIf(s.RoomId != 0xa4, $"D5 entrance blocked at {s.Link.Position}, room {s.RoomId:x2}.");
            for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Up);
            app.Step(16, Vector2.Up);
            foreach (var (room, tile) in new[] { (0xa5,0x7b), (0xa3,0x34), (0x99,0x46), (0x9f,0x42) })
            {
                int keys = s.Inventory.GetDungeonSmallKeys(5);
                s.DebugTravel(4, room);
                s.Memory.SetField("wDisabledObjects", 4);
                s.Link.WarpTo(new((tile & 15) * 16 + 8, (tile & 0xf0) + 24));
                app.Step(14, Vector2.Up);
                app.Step(2, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(45, Vector2.Zero);
                FailIf(s.Inventory.GetDungeonSmallKeys(5) != keys + 1 || !s.Save.HasRoomFlag(4, room, 0x20),
                    $"D5 ${room:x2} key, tile {s.Room.Layout[tile]:x2}, Link {s.Link.Position}, TX_{s.Dialogue.SourceTextId:x4}.");
                if (s.Dialogue.IsOpen) s.Dialogue.Close();
                app.Step(35, Vector2.Zero);
            }
            s.DebugTravel(6, 0x8b);
            s.Link.WarpTo(new(0xd0, 0x48));
            for (int tick = 0; tick < 160 && !s.Inventory.HasDungeonBossKey(5); tick++)
            {
                if (tick % 12 == 0) s.Link.WarpTo(new(0xd0, 0x48));
                app.Step(1, Vector2.Zero);
            }
            FailIf(!s.Inventory.HasDungeonBossKey(5) || !s.Save.HasRoomFlag(4, 0x8b, 0x20),
                $"D5 boss key pickup at {s.Link.Position}, key {s.Inventory.HasDungeonBossKey(5)}, flags {s.Save.GetRoomFlags(4,0x8b):x2}.");
            if (s.Dialogue.IsOpen) s.Dialogue.Close();
            app.Step(45, Vector2.Zero);
            s.DebugTravel(6, 0x8b);
            app.Step(40, Vector2.Zero);
            FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), "D5 boss key returned after collection.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCaveMagnetCrossingRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.MagnetGloves, 0);
            s.Inventory.EquipA(TreasureId.MagnetGloves);
            s.DebugTravel(4, 0x90);
            // the isolated Link item routine has no enemy or interaction updates
            s.Entities.Clear();
            s.Link.WarpTo(new(120, 56));
            if (s.Inventory.MagnetGlovePolarity == 0)
            {
                s.Link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(1, Vector2.Zero);
            }
            s.Link.Face(Vector2I.Left);
            app.Step(6, Vector2.Zero);
            var native = new BraceletRom(s.Room, s.Link.PrecisePosition, 3, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.LoadDungeon(5);
            native.InitializeWalkingAnimation();
            native[0xd009] = 0xff;
            native[0xcc49] = 4;
            native[0xcc4c] = 0x90;
            native[0xcd00] = 1;
            for (int tick = 0; tick < 38; tick++)
            {
                native.UpdateLinkItems(s.FrameCounter + 1, 1);
                app.Step(1, Vector2.Zero, ["attack"], tick == 0 ? ["attack"] : []);
                FailIf(native[0xcc79] != s.Memory.ReadField("wMagnetGloveState") || native.Word(0xd00c) != s.Link.PrecisePosition.X * 256 ||
                    native.Word(0xd00a) != s.Link.PrecisePosition.Y * 256 || native[0xd209] != s.Memory.ReadWramByte(0xd209),
                    $"D5 magnet crossing tick {tick}: Link {s.Link.PrecisePosition}/({native.Word(0xd00c)/256f}, {native.Word(0xd00a)/256f}), " +
                    $"gloves {s.Memory.ReadField("wMagnetGloveState")}/{native[0xcc79]}, angle {s.Memory.ReadWramByte(0xd209)}/{native[0xd209]}.");
            }
            FailIf(s.Link.Position.X >= 81, $"Magnet failed to pull Link across the pit at {s.Link.Position}, state {s.Memory.ReadField("wMagnetGloveState")}, polarity {s.Inventory.MagnetGlovePolarity}.");
            app.Step(1, Vector2.Zero);
            s.DebugTravel(4, 0x9f);
            s.Memory.SetField("wDisabledObjects", 4);
            s.Link.WarpTo(new(168, 88));
            s.Link.Face(Vector2I.Left);
            app.Step(2, Vector2.Zero);
            if (s.Inventory.MagnetGlovePolarity == 0)
            {
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(1, Vector2.Zero);
            }
            for (int tick = 0; tick < 200 && s.Link.FacingVector != Vector2I.Right; tick++)
                app.Step(1, Vector2.Zero, ["attack"], tick == 0 ? ["attack"] : []);
            FailIf(s.Link.FacingVector != Vector2I.Right || s.Link.Position != new Vector2(88, 88),
                $"Spinner stalled at {s.Link.Position}, facing {s.Link.FacingVector}, magnet {s.Memory.ReadField("wMagnetGloveState")}.");
            app.Step(2, Vector2.Zero);
            s.DebugTravel(6, 0xa9);
            // isolate a mid-fall latch under the ceiling magnet from the moving platforms.
            s.Entities.Clear();
            s.Link.WarpTo(new(100, 88));
            s.Link.Face(Vector2I.Up);
            if (s.Inventory.MagnetGlovePolarity == 0) s.Inventory.ReverseMagnetPolarity();
            native = new BraceletRom(s.Room, s.Link.PrecisePosition, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.LoadDungeon(5);
            native.InitializeWalkingAnimation();
            native[0xd009] = 0xff;
            native[0xcc49] = 6;
            native[0xcc4c] = 0xa9;
            native[0xcd00] = 1;
            bool latched = false;
            for (int tick = 0; tick < 16; tick++)
            {
                bool held = tick is >= 4 and < 11;
                native.UpdateLinkItems(s.FrameCounter + 1, held ? 1 : 0);
                app.Step(1, Vector2.Zero, held ? ["attack"] : [], tick == 4 ? ["attack"] : []);
                latched |= (native[0xcc79] & Player.MagnetMoving) != 0;
                FailIf(native[0xcc79] != s.Memory.ReadField("wMagnetGloveState") ||
                    native.Word(0xd00a) != s.Link.PrecisePosition.Y * 256 || native.Word(0xd014) != s.Link.SideScrollSpeedZ,
                    $"Side-view glove tick {tick}, Y {s.Link.PrecisePosition.Y}/{native.Word(0xd00a)/256f}, " +
                    $"speed {s.Link.SideScrollSpeedZ}/{native.Word(0xd014)}, magnet {s.Memory.ReadField("wMagnetGloveState")}/{native[0xcc79]}.");
            }
            FailIf(!latched || !s.Link.SideScrollAirborne, "Releasing the ceiling magnet must start a fresh fall.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsUnicornsCavePuzzles()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            s.Inventory.GiveTreasure(TreasureId.MagnetGloves, 0);
            s.Inventory.EquipA(TreasureId.MagnetGloves);
            StaticObjectState.LoadDungeon(s.Memory, 5);
            s.DebugTravel(4, 0x93);
            foreach (var (start, direction, block, statue) in new[]
            {
                (0x3a, Vector2.Down, 0x5a, 0x55), (0x4a, Vector2.Down, 0x6a, 0x45),
                (0x5a, Vector2.Down, 0x7a, 0x35), (0x79, Vector2.Right, 0x7b, 0x34),
                (0x7a, Vector2.Right, 0x7c, 0x33), (0x8c, Vector2.Up, 0x6c, 0x43)
            })
            {
                s.Link.WarpTo(new((start & 15) * 16 + 8, (start & 0xf0) + 8));
                for (int tick = 0; tick < 100 && s.Room.Layout[block] != 0x25; tick++) app.Step(1, direction);
                app.Step(40, Vector2.Zero);
                FailIf(s.Room.Layout[block] != 0x25 || s.Room.Layout[statue] != 0x25 || s.Rooms.BlockPushAngle != 0,
                    $"$4:93 reverse Armos from ${start:x2}, Link {s.Link.Position}, tiles {s.Room.Layout[block]:x2}/{s.Room.Layout[statue]:x2}, signal {s.Rooms.BlockPushAngle:x2}.");
            }
            FailIf(s.Entities.ActiveTriggers == 0, "Reverse Armos failed to press switch $43.");

            s.DebugTravel(4, 0x9a);
            s.Link.WarpTo(new(120, 136));
            app.Step(5, Vector2.Zero);
            FailIf(s.Entities.Entities<MagnetBall>().Any(), "Darknut room ball appeared before clearing enemies.");
            s.Entities.SetNativeRoomEnemyCount(0);
            app.Step(250, Vector2.Zero);
            FailIf(!s.Entities.Entities<MagnetBall>().Any(), $"Missing ball, source {s.Entities.Entities<MagnetBallSource>().Count}, flags {s.Save.GetRoomFlags(4,0x9a):x2}, count {s.Entities.RoomEnemyCount}.");
            var ball = s.Entities.Entities<MagnetBall>().Single();
            FailIf(ball.Position != new Vector2(72, 56) || !s.Save.HasRoomFlag(4, 0x9a, 0x80),
                $"Falling magnet ball did not land at $38,$48, got {ball.Position}.");
            s.Link.WarpTo(new(136, 56));
            s.Link.Face(Vector2I.Left);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(55, Vector2.Zero, ["attack"]);
            app.Step(2, Vector2.Zero);
            FailIf(Math.Abs(ball.Position.X - 120) > 6, $"Magnet ball did not follow at {ball.Position}.");
            s.Link.WarpTo(new(120, 88));
            s.Link.Face(Vector2I.Up);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(60, Vector2.Zero, ["attack"]);
            app.Step(12, Vector2.Zero);
            FailIf(s.Entities.ActiveTriggers == 0 || !ball.Touches(new(120, 24), 4, 4),
                $"D5 ball at {ball.Position} failed to hold switch $17, triggers {s.Entities.ActiveTriggers:x2}.");
        }
        finally { root.Free(); }
    }
}
