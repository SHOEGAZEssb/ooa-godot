using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private async Task ValidateSeasonsMoblinHouseRom()
    {
        if (DisplayServer.GetName() != "headless") await CompareRenderedHouseMoblin();
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed);
            CompareHouseBlocking(s, app, batched, new(80, 40), Vector2.Right, 0, 100);
            foreach (byte flags in new byte[] { 0, 0x40, 0x80, 0xc0 })
                CompareHouseBlocking(s, app, batched, new(108, 80), Vector2.Up, flags, flags == 0 ? 63 : 57);
            // below the king's feet, the bomb carrier occupies a separate slot.
            CompareHouseBlocking(s, app, batched, new(94, 64), Vector2.Right, 0, 114);
            CompareHouse(s, app, batched, false, false, 0, true, 2);
            CompareHouse(s, app, batched, true, false, 0, false, 2);
            CompareHouse(s, app, batched, false, true, 0, false, 2);
            CompareHouse(s, app, batched, true, true, 0, false, 250);
            CompareHouse(s, app, batched, false, true, 0, true, 245);
            CompareHouse(s, app, batched, false, true, 0x40, true, 245);
            CompareHouse(s, app, batched, false, true, 0x80, true, 260);
        });
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CompareHouse(root._seasonsGameplay!, new ApplicationValidationFixture(root), batched, true, true, 0, true, 445));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CompareHouse(root._seasonsGameplay!, new ApplicationValidationFixture(root), batched, true, true, 0x80, true, 700));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
            s.Inventory.SelectSatchelSeeds(0);
            s.Inventory.EquipA(TreasureId.SeedSatchel);
            s.LoadRoom(0x6f, 0);
            s.Link.WarpTo(PackedPosition(0x57));
            for (int i = 0; i < 80 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
            app.Step(130, Vector2.Zero, batched: batched);
            FailIf(s.Rooms.ActiveGroup != 3 || s.RoomId != 0xaa || s.Entities.PartSlots.Resolve(0) is not SeasonsMoblinHouseBomb,
                $"Great Moblin door reached {s.Rooms.ActiveGroup}:{s.RoomId:x2} at {s.Link.Position}.");
            CompareHouseBackdrop(s.Room, true);
            s.Link.WarpTo(new(0x68, 0x68));
            s.Link.Face(Vector2I.Right);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(35, Vector2.Zero, batched: batched);
            FailIf(s.Memory.ReadField("wcdd7") != 1, "The interior bomb was not armed.");
            s.Link.WarpTo(PackedPosition(0x65));
            for (int i = 0; i < 60 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Down);
            app.Step(320, Vector2.Zero, batched: batched);
            FailIf(s.RoomId != 0x6f || s.Memory.ReadField("wcdd7") != 0 || !s.Save.HasRoomFlag(0, 0x6f, 0x40) ||
                s.Inventory.HealthQuarters == 0 || s.DisabledObjects != 0,
                $"Escape reached {s.Rooms.ActiveGroup}:{s.RoomId:x2} at {s.Link.Position}, armed={s.Memory.ReadField("wcdd7")}.");
            foreach (byte refill in new byte[] { 0, 2, 0 })
            {
                var rom = new BraceletRom(s.Room, s.Link.Position, 2, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc49, 0);
                rom.SetNativeByte(0xcc4c, 0x6f);
                rom.SetNativeByte(0xcc69, refill);
                rom.ApplySeasonsMoblinHouseLayout();
                s.Memory.SetField("wSeedTreeRefilledBitset", refill);
                s.LoadRoom(0x6f, 0);
                foreach (byte pos in new byte[] { 0x36, 0x37, 0x38, 0x46, 0x47, 0x48, 0x56, 0x57, 0x58 })
                    FailIf(s.Room.GetPackedStorageMetatile(pos) != rom[0xcf00 + pos], $"Repaired layout mismatch at ${pos:x2}.");
                FailIf(s.Save.HasGlobalFlag(0x12) != ((rom.ReadNativeByte(0xc6cc) & 4) != 0), "House repair did not persist.");
            }
            foreach (byte flags in new byte[] { 0, 0x40, 0x80, 0xc0 })
            {
                var rom = LoadMoblinHouse(s, new(0x78, flags == 0 ? 0x40 : 0x3b), flags);
                for (int i = 0; i < 12 && !s.Dialogue.IsOpen; i++)
                {
                    int keys = i == 8 ? 1 : 0;
                    app.Step(1, Vector2.Zero, MenuRomActions(keys), MenuRomActions(keys));
                    rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true, parts: true);
                    FailIf(s.Dialogue.IsOpen != (rom.ReadNativeByte(0xcba0) != 0), $"House dialogue flags ${flags:x2} update {i}.");
                }
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != rom.Word(0xcba2) - 0x400,
                    $"King dialogue ${flags:x2} TX_{s.Dialogue.SourceTextId:x4}/ROM {rom.Word(0xcba2):x4}.");
                s.Dialogue.Close();
            }
        });
    }

    private static BraceletRom LoadMoblinHouse(SeasonsGameplaySession s, Vector2 start, byte damage)
    {
        s.Save.SetRoomFlag(3, 0xaa, 0xc0, false);
        s.Save.SetRoomFlag(3, 0xaa, damage);
        s.LoadRoom(0xaa, 0, group: 3);
        s.Link.WarpTo(start);
        s.Link.Face(Vector2I.Up);
        var rom = new BraceletRom(s.Room, start, ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom.InitializeWalkingAnimation();
        rom.SetNativeByte(0xcc49, 3);
        rom.SetNativeByte(0xcc4c, 0xaa);
        rom[0xcd00] = 1;
        rom.ParseObjectAddress(0x6669);
        return rom;
    }

    private static void CompareHouseBlocking(SeasonsGameplaySession s, ApplicationValidationFixture app, bool batched,
        Vector2 start, Vector2 direction, byte damage, int boundary)
    {
        var rom = LoadMoblinHouse(s, start, damage);
        bool horizontal = direction == Vector2.Right;
        int axis = horizontal ? 0xd00d : 0xd00b;
        int update = 0, contacts = 0;
        void Step(int count, Vector2 movement, int buttons) => app.Step(count, movement, batched: batched, afterUpdate: () =>
        {
            int before = 0;
            rom.UpdateLinkItems(++update, buttons, interactions: true, parts: true,
                beforeInteractions: () => before = rom[axis]);
            if (before != rom[axis])
            {
                contacts++;
                FailIf(rom[axis] != boundary, $"Seasons 3:aa unexpected ROM contact at {rom[axis]} from {start}.");
            }
            var expected = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
            FailIf(s.Link.PrecisePosition != expected,
                $"Seasons 3:aa flags ${damage:x2} from {start} update {update} Link {s.Link.PrecisePosition}/ROM {expected}.");
        });
        Step(26, direction, horizontal ? 0x10 : 0x40);
        FailIf(contacts < 2, $"Seasons 3:aa from {start} missed repeated ROM contact at {boundary}.");
        Step(1, Vector2.Zero, 0);
        Step(3, -direction, horizontal ? 0x20 : 0x80);
    }

    private async Task CompareRenderedHouseMoblin()
    {
        var viewport = new SubViewport { Size = new(160, 144), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest };
        AddChild(viewport);
        var root = StartSeasonsAfterImpa(false, viewport);
        try
        {
            var s = root._seasonsGameplay!;
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed);
            s.DebugTravel(3, 0xaa);
            s.Link.WarpTo(new(80, 72));
            new ApplicationValidationFixture(root).Step(2, Vector2.Zero);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await CaptureSeasonsOpeningScreen("great-moblin-house", viewport);
            using Image screen = viewport.GetTexture().GetImage();
            using Image expected = s.Room.RenderBackground();
            var npc = s.Entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x95);
            var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(npc, "_scriptAnimation")[npc.CurrentAnimationFrame];
            using Image sprite = pose.Texture.GetImage();
            expected.BlendRect(sprite, new(Vector2I.Zero, sprite.GetSize()), new Vector2I(120, 40) + (Vector2I)pose.Offset);
            // the bomb and worker can overlap the hands below the face.
            for (int y = 16; y < 40; y++)
            for (int x = 96; x < 144; x++)
                FailIf(screen.GetPixel(x, y + OracleRoomData.GameplayScreenTop) != expected.GetPixel(x, y),
                    $"Great Moblin background and OBJ do not align at ({x},{y}).");
        }
        finally { root.Free(); viewport.Free(); ResetValidationInput(); }
    }

    private static void CompareHouseBackdrop(OracleRoomData room, bool destroyed)
    {
        var graphics = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
        graphics[0xcc49] = 3;
        graphics[0xcc4b] = graphics[0xcc4c] = 0xaa;
        graphics[0xc6cc] = destroyed ? (byte)0x40 : (byte)0;
        graphics[0xcd2a] = 0xff;
        graphics.Call(0x381a, 0); // loadTilesetData
        graphics.Call(0x3737, 0); // loadTilesetGraphics
        graphics.Call(0x3836, 0); // loadTilesetAndRoomLayout
        graphics.Call(0x3a06, 0); // generateVramTilesWithRoomChanges includes the slot 4 upload
        for (int y = 2; y < 6; y++)
        for (int x = 12; x < 18; x++)
        {
            int index = y * 32 + x;
            FailIf(room.GetBackgroundSubtileForValidation(x, y) != graphics.BankByte(3, 0xd800 + index) ||
                room.GetBackgroundAttributeForValidation(x, y) != graphics.BankByte(3, 0xdc00 + index),
                $"Great Moblin backdrop ({x},{y}), destroyed={destroyed}, tile {room.GetBackgroundSubtileForValidation(x,y):x2}/ROM {graphics.BankByte(3,0xd800+index):x2}.");
        }
        foreach (int pos in new[] { 0x16, 0x17, 0x18, 0x26, 0x27, 0x28 })
            CheckSeasonsTilePixels(room, graphics, pos, graphics[0xcf00 + pos], useRoomMap: true);
    }

    private static void CompareHouse(SeasonsGameplaySession s, ApplicationValidationFixture app, bool batched,
        bool inside, bool keep, byte damage, bool armed, int frames)
    {
        int group = inside ? 3 : 0, room = inside ? 0xaa : 0x6f;
        s.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed, keep);
        s.Save.SetRoomFlag(group, room, 0xc0, false);
        s.Save.SetRoomFlag(group, room, damage);
        // the two previous explosions left the same damage byte on both sides of the door.
        if (inside && damage == 0x80) s.Save.SetRoomFlag(0, 0x6f, damage);
        s.LoadRoom(room, 0, group: group);
        bool ignite = inside && armed;
        if (ignite)
        {
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
            s.Inventory.SelectSatchelSeeds(0);
            s.Inventory.EquipA(TreasureId.SeedSatchel);
        }
        var start = ignite ? new Vector2(0x68, 0x68) : new Vector2(0x50, 0x58);
        s.Link.WarpTo(start);
        s.Link.Face(ignite ? Vector2I.Right : Vector2I.Up);
        var rom = new BraceletRom(s.Room, start, ignite ? ObjectDirection.Right : ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom.InitializeWalkingAnimation();
        rom.SetNativeByte(0xcc49, (byte)group);
        rom.SetNativeByte(0xcc4c, (byte)room);
        rom[0xcd00] = 1;
        s.Memory.SetField("wcdd7", (byte)(armed && !inside ? 1 : 0));
        rom.SetNativeByte(0xcc36, (byte)(armed && !inside ? 1 : 0));
        var rng = s.Entities.Random.CaptureState();
        rom[0xff94] = rng.Rng1;
        rom[0xff95] = rng.Rng2;
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
        int update = 0;
        var sounds = s.Sound.AttachPlayRequestAudit();
        void Step(int count, int keys) => app.Step(count, Vector2.Zero, MenuRomActions(keys), batched: batched, afterUpdate: () =>
        {
            update++;
            rom.AdvancePaletteThread();
            rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true, parts: true);
            rom.AdvanceChangedTiles();
            rom.AdvanceScreenShake();
            string context = $"Seasons {group}:{room:x2} damage ${damage:x2} keep={keep} armed={armed} update {update}";
            if (inside && update == 2) CompareHouseBackdrop(s.Room, keep);
            void Check(string field, int actual, int expected) =>
                FailIf(actual != expected, $"{context} {field} ${actual:x}/ROM ${expected:x}.");
            for (int slot = 2; slot < 16; slot++)
            {
                int page = 0xd000 + slot * 256;
                var entity = s.Entities.InteractionSlots.Resolve(slot);
                if (entity is ExclamationMarkRoomEntity mark)
                {
                    Check("exclamation", 0x9f, rom[page + 0x41]);
                    Check("exclamation timer", mark.Counter, rom[page + 0x46]);
                    continue;
                }
                var actor = entity as NativeNpcRoomEntity;
                Check($"slot {slot}", actor?.ReadByte(0x41) ?? 0, rom[page + 0x41]);
                if (actor == null) continue;
                if (actor.ReadByte(0x41) == 0x9a)
                    foreach (int offset in new[] { 0x49, 0x50, 0x54, 0x55 })
                        Check($"slot {slot} +${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                foreach (int offset in new[] { 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x4a, 0x4b, 0x4c, 0x4d, 0x4e, 0x4f })
                    Check($"slot {slot} +${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                if (actor.ReadByte(0x41) is 0x95 or 0x97 && inside && update == 2)
                {
                    var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x97);
                    if (actor.ReadByte(0x41) == 0x95)
                    {
                        // $95:$00 uses the room's preloaded spr_kingmoblin_1 at tile $80.
                        graphics.Call(0x064e, speed: 31, angle: 0x6b, bank: 0, objectPage: 0x80,
                            objectOffset: 0, dataAddress: 0x6f24, restoresBank: false);
                        tileBase = 0;
                    }
                    var poses = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                    var pose = poses[actor.Npc.CurrentAnimationFrame];
                    FailIf(!actor.Npc.Visible, $"{context} slot {slot} was hidden.");
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40, context, tileBase);
                }
            }
            var bomb = s.Entities.PartSlots.Resolve(0) as SeasonsMoblinHouseBomb;
            Check("part", bomb == null ? 0 : 0x16, rom[0xd0c1]);
            Check("bomb state", bomb?.State ?? 0, rom[0xd0c4]);
            Check("bomb delay", bomb?.Counter ?? 0, rom[0xd0c6]);
            foreach (int address in new[] { 0xcc36, 0xcc02, 0xcca4, 0xcfc0, 0xcfd0, 0xcfd1, 0xcc6a })
                Check($"WRAM ${address:x4}", s.Memory.ReadWramByte(address), rom.ReadNativeByte(address));
            Check("outside flags", s.Save.GetRoomFlags(0, 0x6f), rom.ReadNativeByte(0xc76f));
            Check("inside flags", s.Save.GetRoomFlags(3, 0xaa), rom.ReadNativeByte(0xc8aa));
            Check("health", s.Inventory.HealthQuarters, rom.ReadNativeByte(0xc6a2));
            if (rom.ReadNativeByte(0xcc6a) == 3)
                Check("respawn room", s.Save.ReadField("wDeathRespawnBuffer.room"), rom.ReadNativeByte(0xc62c));
            if (inside && damage == 0x80)
            {
                Check("Link X", (int)s.Link.Position.X, rom[0xd00d]);
                Check("Link Y", (int)s.Link.Position.Y, rom[0xd00b]);
                Check("Link ID", s.Memory.ReadWramByte(0xd001), rom[0xd001]);
                if (rom[0xd001] == 8)
                    Check("Link phase", s.Memory.ReadWramByte(0xd005), rom[0xd005]);
                Check("textbox", s.Dialogue.IsOpen ? 1 : 0, rom.ReadNativeByte(0xcba0) == 0 ? 0 : 1);
            }
            if (!inside)
                foreach (byte pos in new byte[] { 0x36, 0x37, 0x38, 0x46, 0x47, 0x48, 0x56, 0x57, 0x58 })
                    Check($"tile ${pos:x2}", s.Room.GetPackedStorageMetatile(pos), rom[0xcf00 + pos]);
            Check("random draws", s.Entities.Random.CaptureState().Calls - rng.Calls, rom.RandomCalls);
            Check("explosions", sounds.Requests.Count(sound => sound == SoundId.SndExplosion),
                rom.Sounds.Count(sound => sound == SoundId.SndExplosion));
        });
        if (ignite)
        {
            Step(8, 0);
            Step(1, 1);
            Step(40, 0);
            FailIf(rom.ReadNativeByte(0xcc36) == 0, "Ember Seed failed to reach PART $16.");
        }
        if (ignite && damage == 0x80)
        {
            while (!s.Dialogue.IsOpen && update < 180) Step(1, 0);
            FailIf(s.Dialogue.SourceTextId != 0x3804 || rom.Word(0xcba2) != 0x3c04, "Expected the Great Moblin's trap dialogue.");
            // six scripted $a2 writes restore the bare floor before the king walks away.
            CompareHouseBackdrop(s.Room, false);
            s.Dialogue.Close();
            rom.SetNativeByte(0xcba0, 0);
            while (!s.Transitions.IsTransitioning && update < frames) Step(1, 0);
            CheckSeasonsInteractionWarp(s, rom, $"Seasons $9b:$00 trap update {update}, departures={rom[0xcfd1]}");
            app.Step(345, Vector2.Zero, batched: batched);
            FailIf(s.RoomId != 0x6f || s.Inventory.HealthQuarters != 0,
                $"After trap {s.Rooms.ActiveGroup}:{s.RoomId:x2} health={s.Inventory.HealthQuarters}, armed={s.Memory.ReadField("wcdd7")}, Link={s.Link.Position}, ID={s.Memory.ReadWramByte(0xd001)}, phase={s.Memory.ReadWramByte(0xd245)}, timer={s.Memory.ReadWramByte(0xd270)}.");
        }
        else Step(frames, 0);
        s.Sound.ClearPlayRequestAudit();
    }
}
