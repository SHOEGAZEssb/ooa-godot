namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsFurnaceRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int group = 3, room = 0x8e, flags = 0xc88e, ores = 0xc69c;
        const int attack = 1, right = 0x10, up = 0x40, settle = 8;
        const int active = 0xcba0, option = 0xcba5, textIndex = 0xcba2;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var slots = s.Entities.InteractionSlots;
        var sounds = s.Sound.AttachPlayRequestAudit();
        var assistants = LoadSeasonsNpcGraphics(0x30);
        // the chief's helmet and the assistants' final spin use the second Subrosian sheet.
        const int secondSheet = 0xfdafb + 3 * 8;
        var bytes = ValidationRom.LoadCleanUs(OracleGame.Seasons).Span;
        assistants.Graphics.Call(0x064e, speed: 31, angle: bytes[secondSheet], bank: 0, objectPage: 0x82,
            objectOffset: 0, dataAddress: (bytes[secondSheet+1] & 127) * 256 + bytes[secondSheet+2], restoresBank: false);
        var thrown = LoadSeasonsNpcGraphics(0x4c, 4);
        var reward = LoadSeasonsNpcGraphics(0x60, 0x5a);
        BraceletRom rom = null!;
        int tick = 0, draws = 0, nativeDraws = 0;
        bool full = false;
        s.Inventory.EquipA(0);
        s.Save.SetGlobalFlag(0x0d, false);
        Enter();
        FailIf(slots.Resolve(2) != null, "$53:$01 appeared before the Autumn Temple was unblocked.");
        s.Save.SetGlobalFlag(0x0d, true);
        Enter();
        Talk(0x270a);
        s.Inventory.GiveTreasure(0x51, 0);
        Enter();
        Talk(0x270a);
        s.Inventory.GiveTreasure(0x50, 0);
        Enter();
        Talk(0x2a00, 1);
        Text(0x2a01);
        Step(settle);
        FailIf((s.Save.ReadWramByte(ores) & 7) != 3 || s.DisabledObjects != 0, "Refusal must keep both ores and release Link.");
        Smelt();
        Enter(revisit: true);
        Talk(0x2a05);
        Step(settle);
        Step(24, right);
        for (int i = 0; i < 80 && !s.Dialogue.IsOpen; i++) Step(keys: up);
        Text(0x003d);
        Step(settle);
        FailIf(!s.Inventory.HasTreasure(0x52) || !s.Save.HasRoomFlag(group, room, 0x20), "Hard Ore pickup did not persist.");
        Enter(revisit: true);
        Talk(0x2a05);
        Step(settle);
        FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), "Collected Hard Ore respawned.");

        // stage both ores again. The native helpers consume them even when every allocation fails.
        s.Inventory.LoseTreasure(0x52);
        s.Save.SetRoomFlag(group, room, 0x60, false);
        s.Inventory.GiveTreasure(0x50, 0);
        s.Inventory.GiveTreasure(0x51, 0);
        Enter();
        full = true;
        while (s.Entities.InteractionSlotAvailable)
        {
            int page = 0xd000 + slots.FindFree() * 256;
            s.Entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Interaction));
            rom[page + 0x40] = 1;
            rom[page + 0x41] = 0x4c;
            rom[page + 0x42] = 9; // inert initialized vase
            rom[page + 0x44] = 1;
        }
        for (int i = 0; i < ObjectSlotPool.Capacity; i++)
        {
            s.Entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Part));
            rom[0xd0c0 + 256 * i] = 1;
        }
        Smelt();
        full = false;
        Enter(revisit: true);
        FailIf(!s.Entities.Entities<GroundTreasurePickup>().Any(), "$6b:$22 did not recover Hard Ore after a failed allocation.");

        // walk north from the front room with both outgoing Subrosians still in their physical slots.
        s.LoadRoom(0x9e, 0, group: group);
        Vector2 edge = new(0x58, 6);
        s.Link.WarpTo(edge);
        s.Link.Face(Vector2I.Up);
        var scroll = new BraceletRom(s.Room, edge, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
        for (int address = 0xc5b0; address < 0xcb00; address++)
            scroll.SetNativeByte(address, rom.ReadNativeByte(address));
        scroll.SetNativeByte(0xcc49, group);
        scroll.SetNativeByte(0xcc4c, 0x9e);
        scroll.SetNativeByte(0xcd00, 1);
        scroll.SetResidentObjectGraphics(1, 7);
        scroll.SetResidentObjectGraphics(2, 8);
        scroll.SetResidentObjectGraphics(3, 0x66);
        scroll.ParseObjectAddress(0x6622);
        app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () => scroll.AdvanceInteractions(s.FrameCounter));
        app.Step(1, Vector2.Up);
        scroll.AdvanceInteractions(s.FrameCounter);
        scroll.BeginScroll();
        scroll.CopyRoom(s.Room);
        scroll.SetNativeByte(0xcc4c, room);
        scroll.ParseObjectAddress(0x709f);
        FailIf(!s.Scrolling || s.RoomId != room || slots.Resolve(4) is not SeasonsHeadSmelter ||
            slots.Resolve(7) is not SeasonsStaticTreasureRoomEntity || scroll[0xd441] != 0x53 || scroll[0xd741] != 0x6b,
            $"Furnace entrance from $3:$9e failed at {s.Link.Position}.");
        int update = 0, last = s.Transitions.ScrollTotalFrames;
        app.StepLogicalUpdates(last + 2, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            scroll.AdvanceInteractions(++update);
            if (update == last) { scroll.FinishScroll(); scroll[0xcd00] = 1; }
            var pickup = s.Entities.Entities<GroundTreasurePickup>().Single();
            FailIf(slots.Resolve(4) is not SeasonsHeadSmelter chief || chief.ReadByte(0x44) != scroll[0xd444] ||
                chief.Npc.CurrentAnimationCounter != scroll[0xd460] || s.Entities.InteractionSlot(pickup) != 8 ||
                scroll[0xd841] != 0x60 || (int)pickup.State != scroll[0xd844] ||
                (slots.Resolve(2) != null) != (scroll[0xd240] != 0), $"Furnace scroll update {update}/{last} differs.");
        });

        void Smelt()
        {
            Talk(0x2a00, 0);
            Text(0x2a02);
            Text(0x2a03);
            Text(0x2a04);
            Step(settle);
            FailIf((s.Save.ReadWramByte(ores) & 7) != 0 || !s.Save.HasRoomFlag(group, room, 0x40) ||
                s.DisabledObjects != 0 || s.Entities.Entities<GroundTreasurePickup>().Any() == full,
                $"$3:$8e smelting did not finish with the expected ore and control state, full={full}.");
        }

        void Enter(bool revisit = false)
        {
            s.LoadRoom(room, 0, group: group);
            Vector2 start = new(0x58, 0x70);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Up);
            var prior = rom;
            rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            if (revisit)
            {
                for (int address = 0xc5b0; address < 0xcb00; address++)
                    rom.SetNativeByte(address, prior.ReadNativeByte(address));
            }
            else rom.LoadSave(s.Save);
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.SetNativeByte(0xcc51, (byte)s.Sound.NativeActiveMusic);
            rom.SetNativeByte(0xcc62, (byte)s.Sound.NativeRoomMusic);
            rom.InitializeWalkingAnimation();
            rom.SetResidentObjectGraphics(1, 7);
            rom.SetResidentObjectGraphics(2, 8);
            rom.SetResidentObjectGraphics(3, 0x66);
            rom.ParseObjectAddress(0x709f); // bank $11 group1Map8eObjectData
            FailIf(slots.Resolve(2) is not SeasonsHeadSmelter || slots.Resolve(5) is not SeasonsStaticTreasureRoomEntity ||
                rom[0xd241] != 0x53 || rom[0xd242] != 1 || rom[0xd541] != 0x6b || rom[0xd542] != 0x22,
                "$3:$8e must place $53:$01 and $6b:$22 around the two assistants.");
            var seed = s.Random.CaptureState() with { Rng1 = 1, Rng2 = 2 };
            s.Random.RestoreState(seed);
            rom[0xff94] = 1;
            rom[0xff95] = 2;
            draws = seed.Calls;
            nativeDraws = rom.RandomCalls;
            s.Sound.ClearPlayRequestAudit();
            tick = 0;
            Step(settle);
            Step(28, up);
            Step(settle);
        }

        void Talk(int expected, int? choice = null)
        {
            Step(keys: attack);
            Text(expected, choice);
        }

        void Text(int expected, int? choice = null)
        {
            for (int i = 0; i < 1800 && !s.Dialogue.IsOpen; i += settle) Step(settle);
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                $"Furnace update {tick} expected TX_{expected:x4}, got TX_{s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}.");
            if (choice.HasValue)
            {
                s.Dialogue.SubmitChoiceForValidation(choice.Value);
                rom.SetNativeByte(option, (byte)choice.Value);
            }
            else s.Dialogue.Close();
            rom.SetNativeByte(active, 0);
        }

        void Step(int count = 1, int keys = 0)
        {
            string[] buttons = keys == attack ? ["attack"] : [];
            app.Step(count, keys == up ? Vector2.Up : keys == right ? Vector2.Right : Vector2.Zero, buttons, buttons, batched, () =>
            {
                tick++;
                // full part slots are staged reservations with no part update.
                rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true, parts: !full);
                rom.AdvanceChangedTiles();
                string at = $"$3:$8e update {tick} batch={batched} full={full}";
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"{at} {field} ${actual:x}/ROM ${expected:x}");
                var rng = s.Random.CaptureState();
                Compare("RNG draws", rng.Calls - draws, rom.RandomCalls - nativeDraws);
                Compare("RNG", rng.Rng1 | rng.Rng2 << 8, rom.Word(0xff94));
                Compare("X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(0xd00c));
                Compare("Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(0xd00a));
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("music", s.Sound.NativeActiveMusic, rom.ReadNativeByte(0xcc51));
                Compare("flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(flags));
                Compare("ores", s.Save.ReadWramByte(ores), rom.ReadNativeByte(ores));
                Compare("pulse", s.Memory.ReadField("wTmpcfc0"), rom[0xcfc0]);
                var effect = s.Entities.Entities<BossDeathExplosionEffect>().SingleOrDefault();
                Compare("explosion", effect == null ? 0 : 1, rom[0xd0c1] == 4 ? 1 : 0);
                if (effect != null)
                {
                    Compare("explosion X", (int)effect.Position.X, rom[0xd0cd]);
                    Compare("explosion Y", (int)effect.Position.Y, rom[0xd0cb]);
                    Compare("explosion visible", effect.Visible ? 1 : 0, rom[0xd0da] >> 7);
                }
                Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom.ReadNativeByte(active) == 0 ? 0 : rom.Word(textIndex) - 0x400);
                foreach (byte pos in new byte[] { 6, 7, 0x16, 0x17 })
                    Compare($"tile ${pos:x2}", s.Room.GetPackedStorageMetatile(pos), rom[0xcf00 + pos]);
                foreach (int cue in new[] { 0x51, 0x77, 0x70, 0x79, 0x4d, 0x4c, 0x31, 0xf0 })
                    Compare($"sound ${cue:x2}", sounds.Requests.Count(id => id == cue), rom.Sounds.Count(id => id == cue));
                for (int slot = 2; slot <= 6; slot++)
                {
                    int page = 0xd000 + slot * 256;
                    var actor = slots.Resolve(slot) as NativeNpcRoomEntity;
                    int id = rom[page + 0x40] == 0 ? 0 : rom[page + 0x41];
                    if (full && slot >= 5) continue;
                    Compare($"slot {slot}", actor?.Npc.Record.Id ?? 0, id == 0x60 ? 0 : id);
                    if (actor == null) continue;
                    foreach (int offset in new[] { 0x40, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x49, 0x4a, 0x4b, 0x4c, 0x4d, 0x4e, 0x4f, 0x50 })
                        Compare($"${page+offset:x4}", actor.ReadByte(offset), rom[page + offset]);
                    Compare($"animation {slot}", actor.Npc.CurrentAnimationCounter, rom[page + 0x60]);
                    if (tick % 16 == 1 || id == 0x4c || rom[0xcfc0] != 0)
                    {
                        var sheet = id == 0x4c ? thrown : assistants;
                        var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation")[actor.Npc.CurrentAnimationFrame];
                        CompareSeasonsInteractionPixels(rom, sheet.Graphics, pose.Texture, pose.Offset, page + 0x40, $"{at} slot {slot}", sheet.TileBase);
                    }
                }
                var pickup = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                int child = rom[0xd541] == 0x60 ? 0xd540 : 0xd640;
                Compare("Hard Ore slot", pickup == null ? 0 : s.Entities.InteractionSlot(pickup),
                    rom[child] != 0 && rom[child + 1] == 0x60 ? (child >> 8) - 0xd0 : 0);
                if (pickup == null) return;
                Compare("Hard Ore state", (int)pickup.State, rom[child + 4]);
                Compare("Hard Ore X", (int)pickup.Position.X, rom[child + 13]);
                Compare("Hard Ore Y", (int)pickup.Position.Y, rom[child + 11]);
                if (pickup.Visible && tick % 16 == 1)
                    CompareSeasonsInteractionPixels(rom, reward.Graphics, SomariaPrivate<Texture2D>(pickup, "_texture"),
                        SomariaPrivate<Vector2>(pickup, "_textureOffset"), child, at, reward.TileBase);
            });
        }
    });
}
