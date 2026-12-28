namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsIngoRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int group = 1, room = 0x99, traded = 0x40, vase = 5, fish = 6, roomFlags = 0xc899;
        const int ingo = 0xd200, enabled = 0x40, state = 0x44, anim = 0x60;
        const int attack = 1, right = 0x10, up = 0x40, settle = 8, timeout = 240;
        const int request = 0x0b2b, offer = 0x0b2c, thanks = 0x0b2d, repeat = 0x0b2e, refusal = 0x0b2f;
        const int warning = 0x0b30, yahoo = 0x0b51, itemGet = 0x0060;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, option = 0xcba5;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var slots = s.Entities.InteractionSlots;
        var collector = LoadSeasonsNpcGraphics(0x57);
        var ceramic = LoadSeasonsNpcGraphics(0x4c, 9);
        var sounds = s.Sound.AttachPlayRequestAudit();
        BraceletRom rom = null!;
        int tick = 0, draws = 0, nativeDraws = 0;
        bool jumped = false;
        s.Inventory.EquipA(0);
        s.Save.SetRoomFlag(group, room, traded, false);
        Enter();
        Talk(request);
        Step(settle);
        FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != null, "Ingo must release Link without a vase.");
        s.Inventory.GiveTreasure(TreasureId.TradeItem, vase);
        Enter();
        Talk(request);
        Text(offer, 1);
        Text(refusal);
        Step(settle);
        FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != vase || s.Save.HasRoomFlag(group, room, traded),
            "Ingo must leave the vase with Link after refusal.");
        Talk(offer, 0);
        Text(yahoo);
        Text(thanks);
        Text(itemGet);
        Step(60);
        FailIf(!jumped || s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != fish ||
            !s.Save.HasRoomFlag(group, room, traded), "Ingo must jump, trade the vase for the fish and release Link.");
        Talk(repeat);
        Step(settle);
        Enter();
        FailIf(slots.Resolve(3) is not SeasonsStaticDecoration, "Ingo's vase must be displayed on re-entry.");
        Talk(repeat);
        Step(settle);

        // Fill every dynamic slot before giveitem. Both spawns fail once and Ingo still records the trade.
        s.Save.SetRoomFlag(group, room, traded, false);
        s.Inventory.GiveTreasure(TreasureId.TradeItem, vase);
        Enter();
        Talk(request);
        Text(offer, 0);
        Text(yahoo);
        Text(thanks);
        var reservations = new List<EnemyAiSlotReservation>();
        try
        {
            while (s.Entities.InteractionSlotAvailable)
            {
                int slot = slots.FindFree();
                var reserved = new EnemyAiSlotReservation();
                slots.Bind(reserved, slot);
                reservations.Add(reserved);
                int page = 0xd000 + slot * 256;
                // Inert initialized $4c:$09 records hold the corresponding native slots.
                rom[page + enabled] = 1;
                rom[page + 0x41] = 0x4c;
                rom[page + 0x42] = 9;
                rom[page + state] = 1;
            }
            Step(settle);
        }
        finally
        {
            foreach (var reserved in reservations)
            {
                int page = 0xd000 + slots.Release(reserved) * 256;
                for (int i = 0; i < 0x40; i++) rom[page + enabled + i] = 0;
                reserved.Node.Free();
            }
        }
        Step(settle);
        FailIf(s.DisabledObjects != 0 || !s.Save.HasRoomFlag(group, room, traded) ||
            s.Inventory.ObtainedTradeItem != vase || slots.Resolve(3) != null,
            "Ingo must finish without retrying either spawn after a full pool.");

        // The airborne guard still clamps Link's Y but defers the warning until he lands.
        s.Inventory.GiveTreasure(TreasureId.Feather, 1);
        s.Inventory.EquipA(TreasureId.Feather);
        Enter(guard: true);
        Step(1, attack | up);
        for (int i = 0; i < 24; i++)
        {
            float previous = s.Link.Position.Y;
            Step(1, up);
            if (s.Link.Position.Y > previous) break;
        }
        FailIf(!s.Link.TopDownAirborne || s.Link.Position.Y != 0x22 || s.DisabledObjects != 0 ||
            rom[ingo + state] != 1, $"Ingo airborne shelf clamp at {s.Link.Position}, state {rom[ingo + state]}.");
        Step(40);
        FailIf(s.Link.TopDownAirborne || s.DisabledObjects != 0, "Ingo must leave Link free to land below the shelf.");
        s.Inventory.EquipA(0);

        // Stage opposite RNG parity, then walk north and let the script choose its own return path.
        foreach (byte route in new byte[] { 0, 1 })
        {
            Enter(guard: true, route);
            for (int i = 0; i < 32 && s.DisabledObjects == 0; i++) Step(1, up);
            FailIf(s.DisabledObjects != 0x80 || s.Link.Position.Y != 0x22, $"Ingo missed the shelf at {s.Link.Position}.");
            Text(warning);
            for (int i = 0; i < timeout && s.DisabledObjects != 0; i++) Step();
            Step(settle);
            FailIf(s.DisabledObjects != 0 || rom[ingo + 0x7f] != route || rom[ingo + state] != 1 ||
                rom.RandomCalls - nativeDraws != 1, $"Ingo failed to finish route {route}.");
        }

        void Enter(bool guard = false, byte route = 0)
        {
            s.LoadRoom(room, 0, group: group);
            Vector2 start = guard ? new(0x58, 0x2c) : new(0x58, 0x48);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Up);
            rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom.InitializeWalkingAnimation();
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
            var seed = s.Entities.Random.CaptureState() with { Rng1 = route, Rng2 = 2 };
            s.Entities.Random.RestoreState(seed);
            rom[0xff94] = route;
            rom[0xff95] = 2;
            draws = seed.Calls;
            nativeDraws = rom.RandomCalls;
            s.Sound.ClearPlayRequestAudit();
            tick = 0;
            Step(settle);
            if (!guard) Step(20, right);
        }

        void Step(int count = 1, int keys = 0)
        {
            string[] buttons = (keys & attack) != 0 ? ["attack"] : [];
            app.Step(count, (keys & up) != 0 ? Vector2.Up : keys == right ? Vector2.Right : Vector2.Zero, buttons, buttons, batched, () =>
            {
                tick++;
                rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"Ingo update {tick} {field} ${actual:x}/ROM ${expected:x}, Link {s.Link.Position}.");
                var actor = (SeasonsIngoRoomEntity)slots.Resolve(2)!;
                foreach (int offset in new[] { enabled, 0x41, state, 0x46, 0x47, 0x49, 0x4b, 0x4d, 0x4e, 0x4f,
                    0x50, 0x54, 0x55, 0x66, 0x67, 0x6b, 0x70, 0x73, 0x7d, 0x7e, 0x7f })
                    Compare($"$57 +${offset:x2}", actor.ReadByte(offset), rom[ingo + offset]);
                Compare("animation", actor.Npc.CurrentAnimationCounter, rom[ingo + anim]);
                Compare("Link X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(0xd00c));
                Compare("Link Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(0xd00a));
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(roomFlags));
                Compare("trade", s.Inventory.ObtainedTradeItem ?? -1,
                    (rom.ReadNativeByte(0xc69a) & 2) != 0 ? rom.ReadNativeByte(0xc6bc) : -1);
                Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                var rng = s.Entities.Random.CaptureState();
                Compare("RNG draws", rng.Calls - draws, rom.RandomCalls - nativeDraws);
                Compare("RNG", rng.Rng1 | rng.Rng2 << 8, rom.Word(0xff94));
                Compare("jump sound", sounds.Requests.Count(cue => cue == 0x53), rom.Sounds.Count(cue => cue == 0x53));
                jumped |= rom[ingo + 0x4f] != 0;
                Pixels(actor, ingo, collector);
                // The fish can still occupy the earlier slot when Ingo spawns the vase.
                foreach (int slot in new[] { 3, 4 })
                {
                    if (slots.Resolve(slot) is EnemyAiSlotReservation) continue;
                    int display = 0xd000 + slot * 256;
                    var decoration = slots.Resolve(slot) as SeasonsStaticDecoration;
                    bool present = rom[display + enabled] != 0 && rom[display + 0x41] == 0x4c;
                    Compare($"vase slot {slot}", decoration == null ? 0 : 1, present ? 1 : 0);
                    if (decoration == null) continue;
                    foreach (int offset in new[] { 0x42, state, 0x4b, 0x4d, 0x5a, 0x66, 0x67 })
                        Compare($"vase +${offset:x2}", decoration.ReadByte(offset), rom[display + offset]);
                    if (rom[display + state] == 0) continue;
                    Compare("vase animation", decoration.Npc.CurrentAnimationCounter, rom[display + anim]);
                    Pixels(decoration, display, ceramic);
                }
            });
        }

        void Pixels(NativeNpcRoomEntity actor, int page, (LinkCollisionRom Graphics, int TileBase) sheet)
        {
            var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
            var pose = frames[actor.Npc.CurrentAnimationFrame];
            CompareSeasonsInteractionPixels(rom, sheet.Graphics, pose.Texture, pose.Offset, page + enabled,
                $"Seasons $1:$99 ${actor.Npc.Record.Id:x2} update {tick}", sheet.TileBase);
        }

        void Talk(int expected, int? choice = null)
        {
            Step(keys: attack);
            Text(expected, choice);
        }

        void Text(int expected, int? choice = null)
        {
            for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                $"Ingo update {tick} expected TX_{expected:x4}, got TX_{s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}.");
            Step(3);
            if (choice.HasValue)
            {
                s.Dialogue.SubmitChoiceForValidation(choice.Value);
                rom.SetNativeByte(option, (byte)choice.Value);
            }
            else s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
        }
    });
}
