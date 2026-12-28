namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTalonRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, ReplayCaveTalon);
    }

    private static void ReplayCaveTalon(FrontendValidationRoot root, bool batched)
    {
        const byte group = 5, room = 0xb6, finished = 0x40, megaphone = 7, mushroom = 8;
        const int stream = 0x6d28, roomFlags = 0xcab6, tradeFlags = 0xc69a, tradeMask = 2, tradeItem = 0xc6bc;
        const int removal = 0xcfde, disabled = 0xcca4, menu = 0xcc02, wakeSound = 0x69;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, option = 0xcba5;
        const int talon = 0x45, display = 0x5d, snore = 0xa0, first = 2, limit = 16;
        const int objects = 0xd000, page = 256, enabled = 0x40, id = 0x41, subId = 0x42, state = 0x44;
        const int counter = 0x46, angle = 0x49, y = 0x4a, x = 0x4c, speed = 0x50, oam = 0x5e;
        const int animationCounter = 0x60, asleep = 0x79, leaving = 0x7a, linkX = 0xd00c, startX = 0x7c;
        const int left = 0x20, attack = 1, settle = 8, timeout = 180, approach = 24, snoreLifetime = 70;
        const int request = 0x0b38, hint = 0x0b39, offer = 0x0b3a, refusal = 0x0b3c;
        const int thanks = 0x0b3b, itemGet = 0x0062, yes = 0, no = 1;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var slots = s.Entities.InteractionSlots;
        var sounds = s.Sound.AttachPlayRequestAudit();
        var poses = new HashSet<(int Id, int Variant, int Oam)>();
        BraceletRom rom = null!;
        int update = 0, soundStart = 0;
        s.Inventory.EquipA(0);
        s.Save.SetRoomFlag(group, room, finished, false);
        Enter();
        Step();
        // Occupy every remaining slot through the display spawn and a snore opportunity.
        const int placeholder = 1, recordSize = 0x40;
        var reservations = new List<EnemyAiSlotReservation>();
        try
        {
            while (s.Entities.InteractionSlotAvailable)
            {
                int slot = slots.FindFree(), at = objects + slot * page;
                var reservation = new EnemyAiSlotReservation();
                slots.Bind(reservation, slot);
                reservations.Add(reservation);
                rom[at + enabled] = 1;
                rom[at + id] = display;
                rom[at + subId] = placeholder;
                rom[at + state] = 1;
            }
            Step(snoreLifetime);
        }
        finally
        {
            foreach (var reservation in reservations)
            {
                int at = objects + slots.Release(reservation) * page;
                for (int i = 0; i < recordSize; i++) rom[at + enabled + i] = 0;
                reservation.Node.Free();
            }
        }
        Step(snoreLifetime * 2);
        FailIf(!poses.Any(p => p.Id == snore) || poses.Any(p => p.Id == display),
            "Talon must resume snoring without retrying a failed Mushroom spawn.");
        Approach();
        Talk(request);
        Text(hint);
        Step(settle);
        FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != null,
            "Talon must release Link after the missing Megaphone hint.");

        s.Inventory.GiveTreasure(TreasureId.TradeItem, megaphone);
        Enter();
        Step(settle);
        Approach();
        Talk(request);
        Text(offer, no);
        Text(refusal);
        Step(settle);
        FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != megaphone || s.Save.HasRoomFlag(group, room, finished),
            "Declining Talon's trade must retain the Megaphone and release Link.");
        Talk(offer, yes);
        Text(thanks);
        Text(itemGet);
        for (int i = 0; i < timeout && slots.Resolve(first) != null; i++) Step();
        Step(settle);
        FailIf(slots.Resolve(first) != null || s.DisabledObjects != 0 || !s.Save.HasRoomFlag(group, room, finished) ||
            s.Inventory.ObtainedTradeItem != mushroom || !rom.Sounds.Contains(wakeSound) ||
            !poses.Any(p => p.Id == snore) || !poses.Any(p => p.Id == display && p.Variant == megaphone) ||
            !poses.Any(p => p.Id == display && p.Variant == mushroom),
            "Expected both displays, a snore, wake sound, Mushroom, room flag $40 and Talon's departure.");
        Enter(revisit: true);
        Step(settle);
        FailIf(slots.Resolve(first) != null || s.Entities.EntityAdapters<SeasonsTradeItemRoomEntity>().Any(),
            "Talon and the Mushroom must stay gone after re-entry.");

        void Enter(bool revisit = false)
        {
            s.LoadRoom(room, 0, group: group);
            s.Link.WarpTo(new(startX, 0x68));
            s.Link.Face(Vector2I.Left);
            var prior = rom;
            rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Left, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            if (revisit)
                foreach (int address in new[] { roomFlags, tradeFlags, tradeItem })
                    rom.SetNativeByte(address, prior.ReadNativeByte(address));
            rom.InitializeWalkingAnimation();
            rom.SetNativeByte(activeGroup, group);
            rom.SetNativeByte(activeRoom, room);
            rom.SetNativeByte(scrollMode, 1);
            for (int at = removal; at <= removal + 1; at++) rom.SetNativeByte(at, prior?.ReadNativeByte(at) ?? 0);
            rom.ParseObjectAddress(stream);
            soundStart = sounds.Requests.Count;
        }

        void Approach()
        {
            Step(approach, left);
            FailIf(s.Link.Position.X >= startX || rom.Word(linkX) != (int)(s.Link.PrecisePosition.X * page),
                $"Talon approach failed at {s.Link.PrecisePosition}, ROM X={rom.Word(linkX) / 256f}.");
        }

        void Step(int count = 1, int keys = 0)
        {
            string[] buttons = keys == attack ? ["attack"] : [];
            app.Step(count, keys == left ? Vector2.Left : Vector2.Zero, buttons, buttons, batched, () =>
            {
                rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                update++;
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"Seasons $5:$b6 update {update} {field} ${actual:x}/ROM ${expected:x}.");
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(disabled));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menu));
                Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(roomFlags));
                Compare("trade", s.Inventory.ObtainedTradeItem ?? -1,
                    (rom.ReadNativeByte(tradeFlags) & tradeMask) != 0 ? rom.ReadNativeByte(tradeItem) : -1);
                Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                Compare("$cfde", s.Memory.ReadWramByte(removal), rom.ReadNativeByte(removal));
                Compare("$cfdf", s.Memory.ReadWramByte(removal + 1), rom.ReadNativeByte(removal + 1));
                Compare("wake sound", sounds.Requests.Skip(soundStart).Count(c => c == wakeSound), rom.Sounds.Count(c => c == wakeSound));
                for (int slot = first; slot < limit; slot++)
                {
                    int at = objects + slot * page;
                    var entity = slots.Resolve(slot);
                    var actor = entity switch
                    {
                        SeasonsTalkNpcRoomEntity npc => npc.Npc,
                        SeasonsTradeItemRoomEntity item => item.Npc,
                        FloatingMusicNoteRoomEntity image => (NpcCharacter)image.Node,
                        _ => null
                    };
                    int expected = rom[at + enabled] != 0 ? rom[at + id] : 0;
                    if (entity is EnemyAiSlotReservation)
                    {
                        Compare("reservation", expected, display);
                        Compare("reserved variant", rom[at + subId], placeholder);
                        continue;
                    }
                    Compare($"slot {slot}", actor?.Record.Id ?? 0, expected is talon or display or snore ? expected : 0);
                    if (actor == null) continue;
                    Compare("variant", actor.Record.SubId, rom[at + subId]);
                    if (expected == talon)
                        Compare("animation counter", actor.CurrentAnimationCounter, rom[at + animationCounter]);
                    foreach (int offset in new[] { state, y, y + 1, x, x + 1 })
                        Compare($"${expected:x2} ${offset:x2}", s.Memory.ReadWramByte(at + offset), rom[at + offset]);
                    if (expected is talon or snore)
                        foreach (int offset in new[] { counter, angle, speed, 0x70, 0x73, asleep, leaving })
                            Compare($"${expected:x2} ${offset:x2}", s.Memory.ReadWramByte(at + offset), rom[at + offset]);
                    if (rom[at + state] == 0 || !poses.Add((expected, actor.Record.SubId, rom.Word(at + oam)))) continue;
                    var (graphics, tileBase) = LoadSeasonsNpcGraphics(expected, actor.Record.SubId);
                    var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor, "_scriptAnimation");
                    var pose = frames[actor.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, at + enabled,
                        $"Seasons $5:$b6 ${expected:x2} update {update}", tileBase);
                }
            });
        }

        void Talk(int expected, int? choice = null)
        {
            Step(keys: attack);
            Text(expected, choice);
        }

        // Supply textbox completion and the same option to both gameplay loops.
        void Text(int expected, int? choice = null)
        {
            for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                $"Talon update {update} expected TX_{expected:x4}, got TX_{s.Dialogue.SourceTextId:x4} at {s.Link.Position}.");
            if (choice.HasValue)
            {
                s.Dialogue.SubmitChoiceForValidation(choice.Value);
                rom.SetNativeByte(option, (byte)choice.Value);
            }
            else s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
        }
    }
}
