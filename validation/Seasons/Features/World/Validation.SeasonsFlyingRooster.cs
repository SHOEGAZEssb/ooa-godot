namespace Oracles;

public sealed partial class ValidationRoot
{
    private enum RoosterReplay { Cross, Stall, FullPool, CancelItems, ClearGrab }

    [Godot.IgnoreMember]
    private void ValidateSeasonsFlyingRoosterRom()
    {
        const int rooster = 0x8c, interaction = 0x40, state = 0x44, returning = 5, flying = 3;
        const int substate = 0x45, angle = 0x49, height = 0x4f, waiting = 1, grabbed = 2, lifting = 1, dropped = 3, takeoff = 4;
        const int grab = 0xcc75, menu = 0xcc02, transitions = 0xccab;
        const byte mountain = 0x1f, cliff = 0x0c;
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(rooster);
        foreach (byte room in new[] { mountain, cliff })
        foreach (var replay in Enum.GetValues<RoosterReplay>())
        {
            bool flap = replay == RoosterReplay.Cross, full = replay == RoosterReplay.FullPool;
            if (room != cliff && full) continue;
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var link = s.Link;
                s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                s.Inventory.EquipA(TreasureId.Bracelet);
                s.Inventory.EquipB(0);
                s.LoadRoom(room, 0, group: 0);
                bool fromLeft = room == mountain && replay == RoosterReplay.Stall;
                Vector2 start = fromLeft ? new(30.25f, 104.5f) : room == mountain ? new(40, 114) : new(24, 50);
                link.WarpTo(start);
                link.Face(fromLeft ? Vector2I.Right : Vector2I.Up);
                var actor = s.Entities.EntityAdapters<SeasonsFlyingRooster>().Single();
                int page = 0xd000 + 0x100 * s.Entities.InteractionSlots.RequireIndex(actor);
                var rom = new BraceletRom(s.Room, start, fromLeft ? 1 : 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcc49, 0);
                rom.SetNativeByte(0xcc4c, room);
                rom.SetNativeByte(0xcd00, 1);
                rom.SetNativeByte(0xcd0d, 121);
                rom.SetResidentObjectGraphics(1, 0x4d);
                rom.ParseObjectAddress(room == mountain ? 0x69e8 : 0x69e2);
                var sounds = root._sound.AttachPlayRequestAudit();
                var poses = new HashSet<(int, int)>();
                int tick = 0;
                bool nativeScrollStarted = false;
                void Step(int keys = 0)
                {
                    string[] buttons = keys == 1 ? ["attack"] : keys == 2 ? ["item"] : [];
                    app.Step(1, Vector2.Zero, buttons, buttons);
                    rom.UpdateLinkItems(++tick, keys, interactions: true);
                    if (s.Scrolling && !nativeScrollStarted)
                    {
                        // The fixture only visits the native object pass, not
                        // the whole cutscene01 tail. Execute its actual marking
                        // routine once when the application admits the scroll.
                        rom.BeginScroll();
                        nativeScrollStarted = true;
                    }
                    string at = $"Seasons $0:${room:x2} $8c {replay} update {tick} state {rom[page + state]}.{rom[page + substate]}";
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{at} {field} ${actual:x}/ROM ${expected:x}.");
                    foreach (int field in new[] { 0x41, 0x42, state, substate, 0x46, interaction, angle, 0x4a, 0x4b, 0x4c,
                        0x4d, 0x4e, height, 0x50, 0x54, 0x55, 0x5a, 0x70, 0x71, 0x72, 0x73, 0x74, 0x75 })
                        Compare($"interaction +${field:x2}", actor.ReadByte(field), rom[page + field]);
                    Compare("Link Y", (int)link.Position.Y, rom[0xd00b]);
                    Compare("Link X", (int)link.Position.X, rom[0xd00d]);
                    Compare("Link Z", link.ItemCreationZFixed & 0xffff, rom.Word(0xd00e));
                    Compare("Link XL", (int)(link.PrecisePosition.X * 256) & 255, rom[0xd00c]);
                    Compare("Link YL", (int)(link.PrecisePosition.Y * 256) & 255, rom[0xd00a]);
                    Compare("Link direction", s.Memory.ReadWramByte(0xd008), rom[0xd008]);
                    Compare("air", s.Memory.ReadField("wLinkInAir"), rom[0xcc5c]);
                    if (rom[page + state] == returning && (sbyte)rom[0xd00f] < 0 && rom.ReadNativeByte(grab) == 0)
                        foreach (int address in new[] { 0xd030, 0xd031, 0xd020 })
                            Compare($"released Link animation ${address:x4}", s.Memory.ReadWramByte(address), rom[address]);
                    bool shadow = (rom[0xd01a] & 0x40) != 0 && (s.FrameCounter & 1) != 0 && (sbyte)rom[0xd00f] < 0;
                    FailIf(link.AirShadowDrawn != shadow, $"{at} Link shadow {link.AirShadowDrawn}/ROM {shadow}.");
                    Compare("rooster draw height", (int)actor.Npc.ScriptDrawOffset.Y, (sbyte)rom[page + height]);
                    Compare("grab", link.NativeBraceletGrabState, rom.ReadNativeByte(grab));
                    Compare("grab byte", s.Memory.ReadField("wLinkGrabState"), rom.ReadNativeByte(grab));
                    Compare("parent", s.Memory.ReadWramByte(0xd201), rom[0xd201]);
                    if (rom.ReadNativeByte(grab) != 0)
                    {
                        Compare("held slot", s.Memory.ReadWramByte(0xd019), rom[0xd019]);
                        Compare("held type", s.Memory.ReadWramByte(0xd018), rom[0xd018]);
                        // The normal pickup source visits retain this actual
                        // physical target until the source clears grab ownership.
                        if (link.IsCarryingObject && rom[page + state] == grabbed &&
                            rom[page + substate] < dropped && (rom[page + 0x40] & 2) != 0)
                        {
                            var linkSlot = TasObjectSlots.Capture(root._gameplaySession!, link, true).Slots["special"][0];
                            FailIf(!linkSlot.fields.TryGetValue("related_obj2", out var held) || held is not int pointer ||
                                pointer != rom.Word(0xd018), $"{at}: held rooster's actual native relation differs.");
                        }
                    }
                    Compare("offset", s.Memory.ReadField("wLinkGrabState2"), rom.ReadNativeByte(0xcc76));
                    Compare("disabled", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menu));
                    Compare("transitions", s.Memory.ReadField("wDisableScreenTransitions"), rom.ReadNativeByte(transitions));
                    Compare("chicken sound", sounds.RequestsFor(SoundId.SndChicken), rom.Sounds.Count(id => id == 0xa0));
                    Compare("animation counter", actor.Npc.CurrentAnimationCounter, rom[page + 0x60]);
                    if (!poses.Add((rom[page + 0x44], actor.Npc.CurrentAnimationFrame))) return;
                    var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                    var pose = frames[actor.Npc.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + interaction, at, tileBase);
                }

                Step();
                Step();
                Step();
                Step(1);
                // release A, then try both item buttons again during the pickup animation.
                Step();
                Step(2);
                Step();
                Step(1);
                FailIf(rom[page + state] != grabbed || rom[page + substate] != lifting || rom.ReadNativeByte(grab) != 0xc2 ||
                    rom.ReadNativeByte(menu) != 1 || rom.ReadNativeByte(transitions) != 1,
                    $"$8c in ${room:x2} did not retain both locks through pickup input.");
                if (replay == RoosterReplay.ClearGrab)
                {
                    // isolated gate fixture without dropLinkHeldItem's writes to the interaction.
                    rom.SetNativeByte(grab, 0);
                    s.Memory.SetField("wLinkGrabState", 0);
                    link.EndCarriedObjectPose();
                    Step();
                    Step();
                    FailIf(rom[page + state] != grabbed || rom[page + substate] != lifting ||
                        rom.ReadNativeByte(menu) != 1 || rom.ReadNativeByte(transitions) != 1,
                        $"$8c in ${room:x2} lost the pickup locks with no drop signal.");
                    continue;
                }
                if (replay == RoosterReplay.CancelItems)
                {
                    // stage an external cancellation with the native Link routine while the Bracelet is lifting.
                    rom.CancelLinkItemUsage();
                    link.ClearNativeItemParents();
                    FailIf(rom[page + substate] != dropped || rom[page + angle] != 0xff ||
                        rom.ReadNativeByte(grab) != 0 || rom.ReadNativeByte(menu) != 1 || rom.ReadNativeByte(transitions) != 1,
                        $"$8c in ${room:x2} linkCancelAllItemUsage did not signal the drop before dispatch.");
                    FailIf(actor.ReadByte(substate) != rom[page + substate] || actor.ReadByte(angle) != rom[page + angle] ||
                        s.Memory.ReadField("wLinkGrabState") != rom.ReadNativeByte(grab) ||
                        s.Memory.ReadField("wMenuDisabled") != rom.ReadNativeByte(menu) ||
                        s.Memory.ReadField("wDisableScreenTransitions") != rom.ReadNativeByte(transitions),
                        $"$8c in ${room:x2} differed before the dropped interaction ran.");
                    Step();
                    FailIf(rom[page + state] != returning || rom.ReadNativeByte(menu) != 0 || rom.ReadNativeByte(transitions) != 1,
                        $"$8c in ${room:x2} unexpected lock cleanup after cancellation.");
                    Step();
                    while (tick < 120 && (rom[page + state] != waiting || rom[page + height] != 0)) Step();
                    FailIf(rom[page + state] != waiting || rom.ReadNativeByte(transitions) != 1,
                        $"$8c in ${room:x2} lost the transition lock before retry.");
                    Step(1);
                    while (tick < 240 && rom.ReadNativeByte(transitions) != 0) Step();
                    FailIf(rom[page + state] != grabbed || rom[page + substate] != takeoff || rom.ReadNativeByte(transitions) != 0,
                        $"$8c in ${room:x2} failed to unlock transitions on the second takeoff.");
                    Step();
                    continue;
                }
                while (tick < 200 && rom[page + state] != flying) Step();
                FailIf(rom[page + state] != flying, $"$8c in ${room:x2} never took flight.");
                var writes = new List<(int Address, byte Value)>();
                if (full)
                {
                    s.Entities.NativeSoundAllocationAliasWritten += (address, value) => writes.Add((address, value));
                    // occupy the remaining slots with stationary actors for the allocation visit.
                    while (s.Entities.InteractionSlotAvailable)
                        s.Entities.TryCreateInteractionEntity(new ExclamationMarkSpawn(new(8, 112), Duration: 255, PlaySound: false));
                    for (int filler = 0xd300; filler < 0xe000; filler += 0x100)
                    {
                        rom[filler + interaction] = 1;
                        rom[filler + 0x41] = rooster;
                        rom[filler + 0x42] = 0x80;
                    }
                }
                while (tick < 800 && rom[page + state] == flying)
                    Step(flap && tick % 2 == 0 ? (tick % 4 == 0 ? 1 : 2) : 0);
                FailIf(rom[page + state] != (flap ? 4 : 6), $"$8c in ${room:x2} unexpected crossing outcome.");
                if (full)
                {
                    FailIf(!writes.SequenceEqual(new (int, byte)[] { (0xc040, rooster), (0xc041, rom.ReadNativeByte(0xc041)),
                        (0xc040, rom.ReadNativeByte(0xc040)) }) || s.Entities.EntityAdapters<SeasonsRoosterFall>().Any(),
                        "INTERAC $8c exhausted allocation lost the sound RAM writes.");
                    Step();
                    continue;
                }
                while (tick < 900 && rom[page + state] != returning) Step();
                Step();
                if (room != cliff || flap)
                {
                    while (tick < 1300 && rom[page + state] != 1) Step();
                    FailIf(rom[page + state] != 1, $"$8c in ${room:x2} never returned home.");
                    Step();
                }
                else
                {
                    var helper = s.Entities.EntityAdapters<SeasonsRoosterFall>().Single();
                    int slot = 0xd000 + 0x100 * s.Entities.InteractionSlots.RequireIndex(helper);
                    FailIf(rom[slot + 0x41] != rooster || rom[slot + 0x42] != 0x80, "Missing INTERAC $8c:$80 fall helper.");
                    while (tick < 900 && rom.ReadNativeByte(0xcc77) != 0x80) Step();
                    FailIf(tick >= 900 || !s.Scrolling || s.RoomId != 0x1c || rom[0xcd02] != 0x82 ||
                        s.Memory.ReadField("wLinkInAir") != rom[0xcc5c], "INTERAC $8c missed the forced south scroll.");
                    rom.AdvanceScreenBoundary();
                    // stage the destination layout and scroll phases in the ROM.
                    rom[page + interaction] = 0;
                    rom.SetNativeByte(0xcc4c, 0x1c);
                    rom.SetNativeByte(0xcd00, 8);
                    rom.CopyRoom(s.Rooms.GetRoom(0, 0x1c));
                    for (int i = 0; i < 50 && s.Scrolling; i++)
                    {
                        app.Step(1, Vector2.Zero);
                        rom.AdvanceInteractions(++tick);
                        FailIf(helper.Finished || rom[slot + interaction] != 3 || link.ScriptedZHigh != 0,
                            $"INTERAC $8c:$80 did not wait for scroll completion on update {i}.");
                    }
                    rom.SetNativeByte(0xcd00, 1);
                    rom[0xd00b] = 10;
                    for (int i = 0; i < 24; i++)
                    {
                        app.Step(1, Vector2.Zero);
                        rom.UpdateLinkItems(++tick, 0, interactions: true);
                        FailIf(!helper.Finished || rom[slot + interaction] != 0 || (int)link.Position.Y != rom[0xd00b] ||
                            link.ItemCreationZFixed != (short)rom.Word(0xd00e) || s.Memory.ReadField("wLinkInAir") != rom[0xcc5c],
                            $"INTERAC $8c:$80 arrival {i} Y {link.Position.Y}/{rom[0xd00b]} Z {link.ItemCreationZFixed}/{(short)rom.Word(0xd00e)} air {s.Memory.ReadField("wLinkInAir")}/{rom[0xcc5c]}.");
                    }
                }
            }
            finally { root.Free(); }
        }
    }
}
