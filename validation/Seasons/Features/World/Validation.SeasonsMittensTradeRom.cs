namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMittensTradeRom()
    {
        foreach (bool batched in BothRomHostSchedules) ReplayMittensTrade(batched);
    }

    private void ReplayMittensTrade(bool batched)
    {
        const byte room = 0xb7, group = 0, saved = 0x40, fish = 6, megaphone = 7;
        const int roomFlags = 0xc7b7, tradeFlags = 0xc69a, tradeMask = 2, tradeItem = 0xc6bc;
        const int signal = 0xcceb, removal = 0xcfde, disabled = 0xcca4, menu = 0xcc02;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, option = 0xcba5;
        const int ownerId = 0x26, catId = 0x25, displayId = 0x5d, firstSlot = 2, displaySlot = 3;
        const int objects = 0xd000, page = 256, enabled = 0x40, id = 0x41, subId = 0x42, state = 0x44;
        const int counter = 0x46, x = 0x4d, y = 0x4b, z = 0x4e, speedZ = 0x54, phase = 0x78, pause = 0x79;
        const int up = 0x40, down = 0x80, attack = 1, settle = 8, timeout = 180, approach = 20;
        const int startY = 0x2c, linkY = 0xd00a;
        const int request = 0x0b31, offer = 0x0b32, thanks = 0x0b33, meow = 0x0b34, reward = 0x0b35;
        const int repeat = 0x0b36, refusal = 0x0b37, itemGet = 0x0061, yes = 0, no = 1;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var slots = s.Entities.InteractionSlots;
            BraceletRom rom = null!;
            int update = 0, ownerSlot = 0, catSlot = 0;
            bool displayed = false, jumped = false;
            var sounds = s.Sound.AttachPlayRequestAudit();
            int soundStart = 0;
            s.Inventory.EquipA(0);
            s.Save.SetRoomFlag(group, room, saved, false);
            Enter(false);
            Talk(request);
            Step(settle);
            FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != null, "Mittens: no-item request must release Link.");
            s.Inventory.GiveTreasure(TreasureId.TradeItem, fish);
            Enter(false);
            Talk(request);
            Text(offer, no);
            Text(refusal);
            Step(settle);
            FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != fish || s.Save.HasRoomFlag(group, room, saved),
                "Mittens: refusing TX_0b32 must keep the fish and release Link.");
            Talk(offer, yes);
            Text(thanks);
            Text(meow);
            Text(reward);
            Text(itemGet);
            Step(settle);
            FailIf(!displayed || !jumped || s.Memory.ReadWramByte(signal) != 0 || s.DisabledObjects != 0 ||
                !s.Save.HasRoomFlag(group, room, saved) || s.Inventory.ObtainedTradeItem != megaphone,
                "Mittens: expected the fish, completed jump, Megaphone and room flag $40.");
            Step(settle, up);
            Step(approach, down);
            Talk(repeat);
            Step(settle);
            Enter(true);
            Talk(repeat);
            Step(settle);

            // Repeat with every free slot occupied for the fish spawn. The script must
            // continue, and a slot freed after TX_0b33 is available for giveitem.
            s.Save.SetRoomFlag(group, room, saved, false);
            s.Inventory.GiveTreasure(TreasureId.TradeItem, fish);
            Enter(false);
            Talk(request);
            Text(offer, yes);
            displayed = jumped = false;
            var reservations = new List<EnemyAiSlotReservation>();
            try
            {
                while (s.Entities.InteractionSlotAvailable)
                {
                    int slot = slots.FindFree();
                    // Already initialized trade displays off the approach path.
                    // Subid 1 stays alive for both values of the removal mask.
                    int at = objects + slot * page;
                    var placeholder = new EnemyAiSlotReservation();
                    slots.Bind(placeholder, slot);
                    reservations.Add(placeholder);
                    rom[at + enabled] = 1;
                    rom[at + id] = displayId;
                    rom[at + subId] = 1;
                    rom[at + state] = 1;
                }
                Text(thanks);
            }
            finally
            {
                foreach (var reservation in reservations)
                {
                    int slot = slots.Release(reservation);
                    // bank0.interactionDelete clears the full record, including state.
                    const int recordSize = 0x40;
                    for (int i = 0; i < recordSize; i++) rom[objects + slot * page + enabled + i] = 0;
                    reservation.Node.Free();
                }
            }
            Text(meow);
            Text(reward);
            Text(itemGet);
            Step(settle);
            FailIf(displayed || !jumped || s.Inventory.ObtainedTradeItem != megaphone || s.DisabledObjects != 0 ||
                !s.Save.HasRoomFlag(group, room, saved), "Mittens: a full fish display pool must not abort the trade or retry the spawn.");

            void Enter(bool rescued)
            {
                s.LoadRoom(room, 0, group: group);
                // Walk south along the grass so the post-trade cat below the owner cannot intercept A.
                s.Link.WarpTo(new(0x68, startY));
                s.Link.Face(Vector2I.Down);
                // Recreate the object stream while retaining the ROM script's own scratch byte.
                byte mask = rom?.ReadNativeByte(removal) ?? 0;
                rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Down, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.SetNativeByte(removal, mask);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(activeGroup, group);
                rom.SetNativeByte(activeRoom, room);
                rom.SetNativeByte(scrollMode, 1);
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                soundStart = sounds.Requests.Count;
                ownerSlot = firstSlot + (rescued ? 1 : 0);
                catSlot = ownerSlot + 2;
                Step(settle);
                Pixels(ownerSlot, ownerId, rescued ? 1 : 0);
                Step(approach, down);
                FailIf(s.Link.Position.Y <= startY || rom.Word(linkY) != (int)(s.Link.PrecisePosition.Y * 256),
                    $"Mittens: approach to $26 failed at {s.Link.PrecisePosition}/{rom.Word(linkY) / 256f}.");
            }

            void Pixels(int slot, int interaction, int variant)
            {
                var actor = (NativeNpcRoomEntity)slots.Resolve(slot)!;
                var (graphics, tileBase) = LoadSeasonsNpcGraphics(interaction, variant);
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, objects + slot * page + enabled,
                    $"Seasons $0:$b7 ${interaction:x2}:${variant:x2} update {update}", tileBase);
            }

            void Step(int count = 1, int keys = 0)
            {
                string[] buttons = keys == attack ? ["attack"] : [];
                var movement = keys == down ? Vector2.Down : keys == up ? Vector2.Up : Vector2.Zero;
                app.Step(count, movement, buttons, buttons, batched, () =>
                {
                    rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                    update++;
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"Seasons $0:$b7 update {update} {field} ${actual:x}/ROM ${expected:x}.");
                    int owner = objects + ownerSlot * page, cat = objects + catSlot * page;
                    var caller = (NativeNpcRoomEntity)slots.Resolve(ownerSlot)!;
                    var mittens = (NativeNpcRoomEntity)slots.Resolve(catSlot)!;
                    Compare("cat ID", rom[cat + id], catId);
                    Compare("owner", caller.Npc.Record.Id, rom[owner + id]);
                    Compare("cat", mittens.Npc.Record.Id, rom[cat + id]);
                    foreach (int offset in new[] { counter, 0x70, 0x73 })
                        Compare($"owner ${offset:x2}", caller.ReadByte(offset), rom[owner + offset]);
                    Compare("input", s.DisabledObjects, rom.ReadNativeByte(disabled));
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menu));
                    Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(roomFlags));
                    Compare("trade", s.Inventory.ObtainedTradeItem ?? -1,
                        (rom.ReadNativeByte(tradeFlags) & tradeMask) != 0 ? rom.ReadNativeByte(tradeItem) : -1);
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                    Compare("$cceb", s.Memory.ReadWramByte(signal), rom.ReadNativeByte(signal));
                    Compare("$cfde", s.Memory.ReadWramByte(removal), rom.ReadNativeByte(removal));
                    foreach (int offset in new[] { phase, pause, x, y, z, z + 1, speedZ, speedZ + 1, 0x70, 0x73 })
                        Compare($"cat ${offset:x2}", mittens.ReadByte(offset), rom[cat + offset]);
                    jumped |= rom[cat + z + 1] != 0;
                    static bool Cue(int cue) => cue is 0x53 or 0x57;
                    FailIf(!sounds.Requests.Skip(soundStart).Where(Cue).SequenceEqual(rom.Sounds.Where(Cue)),
                        $"Mittens update {update} jump or landing sound differs.");
                    int child = objects + displaySlot * page;
                    var display = slots.Resolve(displaySlot) as SeasonsTradeItemRoomEntity;
                    bool hasFish = rom[child + enabled] != 0 && rom[child + id] == displayId && rom[child + subId] == fish;
                    Compare("fish slot", display == null ? 0 : 1, hasFish ? 1 : 0);
                    if (display == null) return;
                    foreach (int offset in new[] { subId, state, x, y })
                        Compare($"fish ${offset:x2}", display.ReadByte(offset), rom[child + offset]);
                    if (displayed || rom[child + state] == 0) return;
                    Pixels(displaySlot, displayId, fish);
                    displayed = true;
                });
            }

            void Talk(int expected, int? choice = null)
            {
                Step(keys: attack);
                Text(expected, choice);
            }

            // Textbox dismissal and option selection are supplied to both gameplay loops.
            void Text(int expected, int? choice = null)
            {
                for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                    $"Mittens update {update} expected TX_{expected:x4}, got {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}, ROM y={rom.Word(linkY)/256f}.");
                if (choice.HasValue)
                {
                    s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    rom.SetNativeByte(option, (byte)choice.Value);
                }
                else s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
            }
        }
        finally { root.Free(); }
    }
}
