namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsGoronRingBoxRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int group = 5, room = 0xc5, stream = 0x6d90, id = 0x3b, placement = 0x16, variant = 6, slot = 2;
        const int page = 0xd200, enabled = 0x40, subId = 0x42, mode = 0x43, substate = 0x45, wait = 0x46;
        const int flags = 0xcac5, completed = 0x40, box = 0xc6c6, number = 0xcba8, vase = 5;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, textOption = 0xcba5;
        const int offer = 0x3709, accepted = 0x370a, repeat = 0x370b, refused = 0x370c, missing = 0x370d, reward = 0x0034;
        const int yes = 0, no = 1, attack = 1, right = 0x10, settle = 8, approach = 72, timeout = 240;
        const int child = 0xd340, treasure = 0x60, getItem = 0x4c;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(id, variant);
        var slots = s.Entities.InteractionSlots;
        var sounds = s.Sound.AttachPlayRequestAudit();
        BraceletRom rom = null!;
        int tick = 0;
        s.Inventory.EquipA(0);

        void Enter(bool revisit = false)
        {
            s.LoadRoom(room, 0, group: group);
            Vector2 start = new(0x48, 0x78);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Right);
            var prior = rom;
            rom = new BraceletRom(s.Room, start, ObjectDirection.Right, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            if (revisit)
                foreach (int address in new[] { flags, box })
                    rom.SetNativeByte(address, prior.ReadNativeByte(address));
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.InitializeWalkingAnimation();
            rom.ParseObjectAddress(stream);
            FailIf(slots.Resolve(slot) is not SeasonsTalkNpcRoomEntity actor || actor.Npc.Record.Id != id ||
                actor.Npc.Record.SubId != placement || rom[page + subId] != placement,
                "Seasons $5:$c5 expected $3b:$16 in slot 2.");
            tick = 0;
            s.Sound.ClearPlayRequestAudit();
            Step(settle);
            Step(approach, right);
            Step(settle);
        }

        void Step(int count = 1, int keys = 0)
        {
            string[] buttons = keys == attack ? ["attack"] : [];
            app.Step(count, keys == right ? Vector2.Right : Vector2.Zero, buttons, buttons, batched, () =>
            {
                rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                string at = $"Seasons $5:$c5 $3b:$16 update {++tick} batched={batched}";
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"{at} {field} ${actual:x}/ROM ${expected:x}, Link {s.Link.Position}.");
                var actor = (SeasonsTalkNpcRoomEntity)slots.Resolve(slot)!;
                foreach (int offset in new[] { subId, mode, substate, wait, 0x4b, 0x4d, 0x66, 0x67, 0x70, 0x73 })
                    Compare($"+${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                Compare("Link X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(0xd00c));
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(flags));
                Compare("Ring Box", s.Inventory.RingBoxLevel, rom.ReadNativeByte(box));
                Compare("item sound", sounds.Requests.Count(cue => cue == getItem), rom.Sounds.Count(cue => cue == getItem));
                var pickup = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                Compare("reward slot", pickup == null ? 0 : s.Entities.InteractionSlot(pickup),
                    rom[child] != 0 && rom[child + 1] == treasure ? slot + 1 : 0);
                if (pickup != null) Compare("reward state", (int)pickup.State, rom[child + 4]);
                Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + enabled, at, tileBase);
            });
        }

        void Text(int expected, int? choice = null)
        {
            for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                $"Seasons $3b:$16 expected TX_{expected:x4}, got {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4} at {s.Link.Position}.");
            if (expected == reward)
            {
                Step();
                var pickup = s.Entities.Entities<GroundTreasurePickup>().Single();
                var sheet = LoadSeasonsNpcGraphics(treasure, rom[child + 2]);
                CompareSeasonsInteractionPixels(rom, sheet.Graphics, SomariaPrivate<Texture2D>(pickup, "_texture"),
                    SomariaPrivate<Vector2>(pickup, "_textureOffset"), child, "Seasons $3b:$16 Ring Box", sheet.TileBase);
            }
            if (choice.HasValue)
            {
                s.Dialogue.SubmitChoiceForValidation(choice.Value);
                rom.SetNativeByte(textOption, (byte)choice.Value);
            }
            else s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
        }

        void Repeat(int expected)
        {
            Step(settle);
            Step(keys: attack);
            Text(expected);
            Step(settle);
            FailIf(s.DisabledObjects != 0, $"Seasons $3b:$16 held input after TX_{expected:x4}.");
        }

        foreach (var (level, choice) in new[] { (0, yes), (1, no), (1, yes), (2, yes), (3, yes) })
        {
            if (level == 2) s.Inventory.GiveTreasure(TreasureId.TradeItem, vase);
            s.Save.SetRoomFlag(group, room, completed, false);
            if (level != 0) s.Inventory.GiveTreasure(TreasureId.RingBox, level);
            FailIf(s.Inventory.RingBoxLevel != level || s.Inventory.HasTreasure(TreasureId.RingBox) != (level != 0),
                $"Seasons $3b:$16 expected starting Ring Box level {level}.");
            Enter();
            Step(keys: attack);
            Text(offer, choice);
            if (choice == no || level == 0)
            {
                int response = choice == no ? refused : missing;
                Text(response);
                Repeat(response);
                FailIf(s.Inventory.RingBoxLevel != level || s.Save.HasRoomFlag(group, room, completed),
                    $"Seasons $3b:$16 awarded an upgrade after TX_{response:x4}.");
                continue;
            }
            Text(accepted);
            Text(reward);
            for (int i = 0; i < 2; i++)
                FailIf(s.Memory.ReadField("wTextNumberSubstitution", i) != rom.ReadNativeByte(number + i),
                    $"Seasons $3b:$16 level {level} reward capacity byte {i} differs.");
            Repeat(repeat);
            FailIf(s.Inventory.RingBoxLevel != (level == 1 ? 2 : 3) || !s.Save.HasRoomFlag(group, room, completed),
                $"Seasons $3b:$16 failed to finish the level {level} upgrade.");
            Enter(revisit: true);
            Repeat(repeat);
        }

        // A failed giveitem still falls through to orroomflag $40.
        s.Save.SetRoomFlag(group, room, completed, false);
        s.Save.WriteField("wRingBoxLevel", 1);
        Enter();
        Step(keys: attack);
        Text(offer, yes);
        Text(accepted);
        var reservations = new List<EnemyAiSlotReservation>();
        try
        {
            while (s.Entities.InteractionSlotAvailable)
            {
                int index = slots.FindFree(), at = 0xd040 + index * 256;
                var reservation = new EnemyAiSlotReservation();
                slots.Bind(reservation, index);
                reservations.Add(reservation);
                // Inert initialized $4c:$09 decorations occupy the corresponding ROM slots.
                rom[at] = 1;
                rom[at + 1] = 0x4c;
                rom[at + 2] = 9;
                rom[at + 4] = 1;
            }
            Step(settle);
        }
        finally
        {
            foreach (var reservation in reservations)
            {
                int at = 0xd040 + slots.Release(reservation) * 256;
                for (int i = 0; i < 0x40; i++) rom[at + i] = 0;
                reservation.Node.Free();
            }
        }
        Repeat(repeat);
        FailIf(s.Inventory.RingBoxLevel != 1 || !s.Save.HasRoomFlag(group, room, completed),
            "Seasons $3b:$16 must record completion without upgrading the box when all slots are occupied.");
    });
}
