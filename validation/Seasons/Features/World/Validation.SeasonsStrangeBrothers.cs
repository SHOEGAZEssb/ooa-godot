namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsStealingFeatherRom()
    {
        foreach (var (batched, jump, available) in new[]
            { (false, false, 3), (true, false, 3), (false, true, 3), (false, false, 0), (false, false, 1), (false, false, 2) })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var start = new Vector2(0x80, 0x28);
                BraceletRom Enter(int room, int stream)
                {
                    s.Link.WarpTo(start);
                    s.LoadRoom(room, 0, group: 1);
                    s.Link.Face(Vector2I.Up);
                    var native = new BraceletRom(s.Room, start, 0, 0xff, game: OracleGame.Seasons);
                    native.LoadSave(s.Save);
                    native.InitializeWalkingAnimation();
                    native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), 1);
                    native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
                    native.SetNativeByte(0xcc51, (byte)s.Sound.NativeActiveMusic);
                    native.SetNativeByte(0xcc62, (byte)s.Sound.NativeRoomMusic);
                    native.ParseObjectAddress(stream);
                    return native;
                }

                for (int flag = 0x0e; flag <= 0x12; flag++) s.Save.SetGlobalFlag(flag);
                var reset = Enter(0x52, 0x6f7e);
                FailIf(!s.Save.HasGlobalFlag(0x10), "$6e:$02 cleared flags before its first visit.");
                app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    reset.AdvanceInteractions(s.Entities.FrameCounter);
                    foreach (int address in new[] { 0xc6cb, 0xc6cc })
                        FailIf(s.Save.ReadWramByte(address) != reset.ReadNativeByte(address), $"1:52 flags at ${address:x4} differ.");
                    FailIf(s.Entities.EntityAdapters<SeasonsStrangeBrothers>().Any(x => !x.Finished), "$6e:$02 remained active.");
                });
                s.Inventory.GiveTreasure(TreasureId.Feather, 1);
                s.Inventory.EquipA(TreasureId.Feather);
                // the portal at $63 is south of the lava. Jump from the southern bank,
                // or walk into the positive X edge from the eastern path.
                if (jump) start = new(0x38, 0x54);
                var rom = Enter(0x53, 0x6f87);
                if (available < 3) FillBrotherSlots(s, rom, available);
                var sounds = s.Sound.AttachPlayRequestAudit();
                var brothers = LoadSeasonsNpcGraphics(0x30);
                var feather = LoadSeasonsNpcGraphics(0x6e);
                int tick = 0;
                void Compare(string field, int actual, int expected)
                {
                    FailIf(actual != expected, $"1:53 jump={jump} slots={available} update {tick} {field} ${actual:x} ROM ${expected:x}");
                }

                void Step(int count, int keys = 0) => app.Step(count, (keys & 0x40) != 0 ? Vector2.Up :
                    keys == 0x20 ? Vector2.Left : Vector2.Zero, (keys & 1) != 0 ? ["attack"] : [],
                    (keys & 1) != 0 ? ["attack"] : [], batched, () =>
                {
                    tick++;
                    rom.UpdateLinkItems(s.Entities.FrameCounter, keys, interactions: true);
                    foreach (string field in new[] { "wDisabledObjects", "wMenuDisabled", "wLinkForceState", "wcc50", "wTmpcfc0" })
                        Compare(field, s.Memory.ReadField(field), rom.ReadNativeByte(s.Memory.FieldAddress(field)));
                    Compare("X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(0xd00c));
                    Compare("Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(0xd00a));
                    Compare("Z", s.Link.ScriptedZHigh, rom[0xd00f]);
                    Compare("direction", s.Memory.ReadWramByte(0xd008), rom[0xd008]);
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(0xcba0) == 0 ? 0 : rom.Word(0xcba2) - 0x400);
                    Compare("music", s.Sound.NativeActiveMusic, rom.ReadNativeByte(0xcc51));
                    foreach (int cue in new[] { 0xcc, 0x0b, 0x85, 0x5e, rom.ReadNativeByte(0xcc62) })
                        Compare($"cue ${cue:x2}", sounds.Requests.Count(x => x == cue), rom.Sounds.Count(x => x == cue));
                    Compare("room flags", s.Save.GetRoomFlags(1, 0x53), rom.ReadNativeByte(0xc853));
                    for (int a = 0xc680; a <= 0xc695; a++) Compare($"${a:x4}", s.Save.ReadWramByte(a), rom.ReadNativeByte(a));
                    for (int a = 0xc62b; a <= 0xc630; a++) Compare($"${a:x4}", s.Save.ReadWramByte(a), rom.ReadNativeByte(a));
                    Compare("feather X", s.Memory.ReadWramByte(0xcfc1), rom.ReadNativeByte(0xcfc1));
                    if (rom.ReadNativeByte(0xcc3d) != 0)
                    {
                        Compare("respawn Y", (int)s.Link.LocalRespawnPosition.Y, rom.ReadNativeByte(0xcc3d));
                        Compare("respawn X", (int)s.Link.LocalRespawnPosition.X, rom.ReadNativeByte(0xcc3e));
                    }
                    CompareStrangeBrothers(s, rom, "1:53", tick, Compare, brothers, feather);
                });
                Step(3);
                if (jump)
                {
                    Step(1, 0x41);
                    Step(27, 0x40);
                    FailIf(!s.Link.TopDownAirborne || s.Link.Position.Y >= 0x3b || s.DisabledObjects != 0,
                        $"Airborne $6e:$01 contact at {s.Link.Position}, Z {s.Link.ScriptedZHigh:x2} must wait for landing.");
                    Step(5, 0x40);
                }
                else Step(20, 0x20);
                if (available < 3)
                {
                    Step(200);
                    FailIf(!s.Inventory.HasTreasure(0x17) || s.DisabledObjects == 0 || s.Dialogue.IsOpen ||
                        s.Save.HasRoomFlag(1, 0x53, 0x40) != (available > 0),
                        $"1:53 with {available} free slots must wait for a missing child without removing the feather.");
                    continue;
                }
                foreach (int text in new[] { 0x2800, 0x0036 })
                {
                    for (int i = 0; i < 350 && !s.Dialogue.IsOpen; i++) Step(1);
                    Step(3);
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text, $"1:53 expected TX_{text:x4} at update {tick}.");
                    // the ROM fixture executes gameplay only. Stage both textbox closures.
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                }
                Step(10);
                FailIf(!s.Inventory.HasTreasure(0x1e) || s.Inventory.HasTreasure(0x17) || s.DisabledObjects != 0 ||
                    !s.Save.HasRoomFlag(1, 0x53, 0x40), "1:53 did not complete the exchange and restore control.");
                start = new(0x80, 0x28);
                var repeat = Enter(0x53, 0x6f87);
                app.Step(20, Vector2.Left, batched: batched, afterUpdate: () =>
                {
                    repeat.UpdateLinkItems(s.Entities.FrameCounter, 0x20, interactions: true);
                    FailIf(s.Entities.EntityAdapters<SeasonsStrangeBrothers>().Any(a => !a.Finished) ||
                        repeat[0xd340] != 0 || s.DisabledObjects != 0 || repeat.ReadNativeByte(0xcca4) != 0,
                        "1:53 flagged re-entry must retire $6e:$01 before contact.");
                    Compare("repeat walk", (int)(s.Link.PrecisePosition.X * 256), repeat.Word(0xd00c));
                });
                if (!batched && !jump) FollowStrangeBrothers(s, app);
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsStrangeBrothersHouseRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var brothers = LoadSeasonsNpcGraphics(0x30);
                // group 3's house uses the group 1 object stream. Stage the south doorway.
                var start = new Vector2(0x50, 0x68);
                foreach (bool repeat in new[] { false, true })
                {
                    s.Link.WarpTo(start);
                    s.LoadRoom(0xb2, 0, group: 3);
                    s.Link.Face(Vector2I.Up);
                    var rom = new BraceletRom(s.Room, start, ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(0xcc49, 3);
                    rom.SetNativeByte(0xcc4c, 0xb2);
                    rom.SetNativeByte(0xcd00, 1);
                    rom.ParseObjectAddress(0x70b1);
                    int tick = 0;
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"3:b2 repeat={repeat} update {tick} {field} ${actual:x} ROM ${expected:x}");
                    void Step(int count) => app.Step(count, Vector2.Up, batched: batched, afterUpdate: () =>
                    {
                        tick++;
                        rom.UpdateLinkItems(s.Entities.FrameCounter, 0x40, interactions: true);
                        foreach (string field in new[] { "wDisabledObjects", "wMenuDisabled", "wTmpcfc0" })
                            Compare(field, s.Memory.ReadField(field), rom.ReadNativeByte(s.Memory.FieldAddress(field)));
                        Compare("seen flag", s.Save.ReadWramByte(0xc6cb), rom.ReadNativeByte(0xc6cb));
                        Compare("Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(0xd00a));
                        Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                            rom.ReadNativeByte(0xcba0) == 0 ? 0 : rom.Word(0xcba2) - 0x400);
                        CompareStrangeBrothers(s, rom, "3:b2", tick, Compare, brothers);
                    });
                    Step(3);
                    if (repeat)
                    {
                        FailIf(s.Entities.EntityAdapters<SeasonsStrangeBrothers>().Any(a => !a.Finished) ||
                            s.DisabledObjects != 0 || s.Link.Position.Y >= start.Y, "3:b2 seen brothers must leave Link free to walk.");
                        continue;
                    }
                    foreach (int text in new[] { 0x2801, 0x2802 })
                    {
                        for (int i = 0; i < 80 && !s.Dialogue.IsOpen; i++) Step(1);
                        Step(3);
                        FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text, $"3:b2 expected TX_{text:x4} at update {tick}.");
                        // stage textbox closure on both sides of the gameplay-only comparison.
                        s.Dialogue.Close();
                        rom.SetNativeByte(0xcba0, 0);
                    }
                    for (int i = 0; i < 80 && s.DisabledObjects != 0; i++) Step(1);
                    var stopped = s.Link.PrecisePosition;
                    Step(2);
                    FailIf(!s.Save.HasGlobalFlag(0x0f) || s.DisabledObjects != 0 || s.Link.PrecisePosition.Y >= stopped.Y,
                        "3:b2 did not set the seen flag and release Link after both brothers ran left.");
                }

                // the exterior reset should allow a fresh scene through the actual door.
                s.LoadRoom(0x52, 0, group: 1);
                s.Link.WarpTo(PackedPosition(0x41));
                for (int i = 0; i < 60 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
                for (int i = 0; i < 300 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                FailIf(s.Rooms.ActiveGroup != 3 || s.RoomId != 0xb2 || s.Dialogue.SourceTextId != 0x2801 ||
                    s.Save.HasGlobalFlag(0x0f), $"1:52 door reached {s.Rooms.ActiveGroup}:{s.RoomId:x2} at {s.Link.Position} without a fresh scene.");
            }
            finally { root.Free(); }
        }
    }

    private static void CompareStrangeBrothers(SeasonsGameplaySession s, BraceletRom rom, string room, int tick,
        Action<string, int, int> Compare, (LinkCollisionRom Graphics, int TileBase) brothers,
        (LinkCollisionRom Graphics, int TileBase) feather = default)
    {
        for (int slot = 0; slot < ObjectSlotPool.Capacity; slot++)
        {
            int page = 0xd000 + slot * 256;
            var actor = s.Entities.InteractionSlots.Resolve(slot) as SeasonsStrangeBrothers;
            bool expected = rom[page + 0x40] != 0 && rom[page + 0x41] is 0x6e or 0x30;
            Compare($"slot {slot}", actor is null ? 0 : 1, expected ? 1 : 0);
            if (actor is null) continue;
            foreach (int offset in new[] { 0x40, 0x41, 0x42, 0x44, 0x45, 0x46, 0x47, 0x49, 0x4a, 0x4b, 0x4c, 0x4d,
                0x4e, 0x4f, 0x50, 0x54, 0x55, 0x5a, 0x5c, 0x66, 0x67 })
                Compare($"${page+offset:x4}", actor.ReadByte(offset), rom[page + offset]);
            Compare($"visible {slot}", actor.Npc.Visible ? 0x80 : 0, rom[page + 0x5a] & 0x80);
            if (rom[page + 0x41] == 0x6e && rom[page + 0x42] == 1)
            {
                Compare($"logic-only trigger {slot}", actor.Npc.IsLogicOnly ? 1 : 0, 1);
                Compare($"trigger animation counter {slot}", actor.ReadByte(0x60), rom[page + 0x60]);
                Compare($"trigger animation parameter {slot}", actor.ReadByte(0x61), rom[page + 0x61]);
            }
            if (actor.Npc.Visible)
            {
                Compare($"animation {slot}", actor.Npc.CurrentAnimationCounter, rom[page + 0x60]);
                Compare($"draw Y {slot}", (int)actor.Npc.ScriptDrawOffset.Y, unchecked((sbyte)rom[page + 0x4f]));
                Compare($"priority {slot}", ObjectDrawPriority.ToVisibleBucket(actor.Npc.ZIndex), rom[page + 0x5a] & 3);
                if (tick % 8 == 0)
                {
                    var (graphics, tileBase) = actor.Npc.Record.Id == 0x30 ? brothers : feather;
                    var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation")[actor.Npc.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40,
                        $"{room} slot {slot} update {tick}", tileBase);
                }
            }
        }
    }
}
