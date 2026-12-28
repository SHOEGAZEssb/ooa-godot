namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMoblinKeepEntranceRom()
    {
        CheckKeepArrivalAndMount();
        foreach (bool linked in new[] { false, true })
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                const int room = 0x5c, first = 2, child = 3, triggerPage = 0xd200, kingPage = 0xd300;
                var slots = s.Entities.InteractionSlots;
                BraceletRom Load(Vector2 start, bool destroyed = false)
                {
                    s.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed, destroyed);
                    s.Link.WarpTo(start);
                    s.LoadRoom(room, 0);
                    var rom = new BraceletRom(s.Room, start, 3, 0xff, game: OracleGame.Seasons);
                    rom.LoadSave(s.Save);
                    rom.SetNativeByte(0xcc01, (byte)(linked ? 1 : 0));
                    rom.SetNativeByte(0xcc49, 0);
                    rom.SetNativeByte(0xcc4c, room);
                    rom[0xcd00] = 1;
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
                    FailIf(rom[triggerPage + 0x41] != 0xab || slots.Resolve(first) is not SeasonsMoblinKeepEntrance,
                        "Seasons 0:5c must place $ab:$00 in the first free interaction slot.");
                    return rom;
                }

                foreach (var (x, destroyed, admitted) in new[] { (0x3c, false, false), (0x3d, false, true), (0x70, true, false) })
                {
                    var rom = Load(new(x, 0x40), destroyed);
                    app.Step(1, Vector2.Zero);
                    rom.AdvanceInteractions(1);
                    FailIf((slots.Resolve(first) != null) != admitted || (rom[triggerPage + 0x40] != 0) != admitted ||
                        (slots.Resolve(child) != null) != admitted || (rom[kingPage + 0x40] != 0) != admitted ||
                        s.DisabledObjects != 0 || s.Dialogue.IsOpen, $"Keep admission at X=${x:x2}, destroyed={destroyed}.");
                }

                foreach (bool repeat in new[] { false, true })
                {
                    bool full = repeat && batched;
                    var rom = Load(new(150, 64));
                    FailIf(s.Save.HasRoomFlag(0, room, 0x40) != repeat, "Keep visit flag lost on re-entry.");
                    // already initialized trade displays fill the pool without touching the entrance.
                    while (full && s.Entities.InteractionSlotAvailable)
                    {
                        int slot = slots.FindFree(), page = 0xd000 + slot * 256;
                        slots.Bind(new EnemyAiSlotReservation(s.Link), slot);
                        rom[page + 0x40] = rom[page + 0x42] = rom[page + 0x44] = 1;
                        rom[page + 0x41] = 0x5d;
                    }
                    int update = 0;
                    void Step(int count, bool left = false) => app.Step(count, left ? Vector2.Left : Vector2.Zero,
                        batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(++update, left ? 0x20 : 0, interactions: true, parts: true);
                        string context = $"0:5c linked={linked}, repeat={repeat}, full={full}, update {update}";
                        void Check(string field, int actual, int expected) =>
                            FailIf(actual != expected, $"{context} {field} ${actual:x} vs ROM ${expected:x}.");
                        var trigger = slots.Resolve(first) as SeasonsMoblinKeepEntrance;
                        Check("trigger", trigger == null ? 0 : 1, rom[triggerPage + 0x40]);
                        if (trigger != null)
                            foreach (int offset in new[] { 0x44, 0x4b, 0x4d, 0x66, 0x67, 0x70, 0x73 })
                                Check($"trigger +${offset:x2}", trigger.ReadByte(offset), rom[triggerPage + offset]);
                        var king = slots.Resolve(child) as NativeNpcRoomEntity;
                        Check("king", king?.Npc.Record.Id ?? 0, rom[kingPage + 0x41] == 0x95 ? 0x95 : 0);
                        if (king != null)
                        {
                            foreach (int offset in new[] { 0x42, 0x44, 0x4b, 0x4d })
                                Check($"king +${offset:x2}", king.ReadByte(offset), rom[kingPage + offset]);
                            if (update == 2)
                            {
                                var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x95, 3);
                                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(king.Npc, "_scriptAnimation");
                                var pose = frames[king.Npc.CurrentAnimationFrame];
                                FailIf(!king.Npc.Visible, $"{context} invisible Great Moblin.");
                                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, kingPage + 0x40, context, tileBase);
                            }
                        }
                        Check("disabled", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                        Check("force state", s.Memory.ReadField("wLinkForceState"), rom.ReadNativeByte(0xcc6a));
                        Check("Link X", (int)s.Link.Position.X, rom[0xd00d]);
                        Check("room flag", s.Save.GetRoomFlags(0, room), rom.ReadNativeByte(0xc75c));
                        Check("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                            rom.ReadNativeByte(0xcba0) != 0 ? rom.Word(0xcba2) - 0x400 : 0);
                        Check("protection", (int)s.Link.InvincibilityFrames, unchecked((sbyte)rom[0xd02b]));
                    });
                    Step(3, true);
                    while (!s.Dialogue.IsOpen && update < 24) Step(1, true);
                    int text = 0x3f00 + (linked ? 2 : 0) + (repeat ? 1 : 0);
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text, $"Missing keep TX_{text:x4}.");
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                    Step(6);
                    var position = s.Link.Position;
                    Step(5, true);
                    FailIf(s.Link.Position.X >= position.X || slots.Resolve(first) != null || s.DisabledObjects != 0 ||
                        !s.Save.HasRoomFlag(0, room, 0x40) || (slots.Resolve(child) is NativeNpcRoomEntity) == full,
                        $"Keep TX_{text:x4} failed to release Link or retain the spawned king.");
                }
            }
            finally { root.Free(); }
        }
    }

    private void CheckKeepArrivalAndMount()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Link.WarpTo(new(12, 72));
            s.LoadRoom(0x5d, 0);
            for (int i = 0; i < 32 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Left);
            for (int i = 0; i < 120 && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
            FailIf(s.RoomId != 0x5c || s.Transitions.IsTransitioning || s.Dialogue.IsOpen,
                $"Sunken City west exit failed at 0:{s.RoomId:x2} {s.Link.Position}.");
            for (int i = 0; i < 32 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Left);
            FailIf(s.Dialogue.SourceTextId != 0x3f00, $"No toll after the west exit at {s.Link.Position}.");
            s.Dialogue.Close();
            app.Step(6, Vector2.Zero);

            // isolate three interaction visits before the rider copy. Only D1 is inside the trigger.
            var link = new Vector2(0x30, 0x40);
            s.Link.WarpTo(link);
            CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, SpecialObjectId.Ricky, new(0x70, 0x40), ObjectDirection.Left);
            s.LoadRoom(0x5c, 0);
            s.Link.WarpTo(link);
            var rom = new BraceletRom(s.Room, link, 3, 0xff, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, 0x5c));
            rom.SetNativeByte(0xcc48, 0xd1);
            rom[0xd100] = 3; rom[0xd101] = 0x0b; rom[0xd104] = 5;
            rom[0xd10b] = 0x40; rom[0xd10d] = 0x70; rom[0xd126] = rom[0xd127] = 6;
            s.Memory.SetWramByte(0xd10f, rom[0xd10f] = 0xf0);
            s.Memory.SetWramByte(0xd12d, rom[0xd12d] = 5);
            for (int i = 1; i <= 3; i++)
            {
                rom.AdvanceInteractions(i);
                s.Entities.UpdateNativeInteractionPass(s.Link, i);
                FailIf(s.DisabledObjects != rom.ReadNativeByte(0xcca4) || s.Link.InvincibilityFrames != 0 ||
                    s.Memory.ReadWramByte(0xd12b) != rom[0xd12b] || s.Memory.ReadWramByte(0xd12d) != rom[0xd12d],
                    $"Keep mounted trigger at visit {i}, mask {s.DisabledObjects}/{rom.ReadNativeByte(0xcca4)}, protection {s.Memory.ReadWramByte(0xd12b)}/{rom[0xd12b]}.");
            }
            FailIf(s.DisabledObjects != 0x91 || rom[0xd12b] != 0x80, "Airborne rider missed the keep collision trigger.");
        }
        finally { root.Free(); }
    }
}
