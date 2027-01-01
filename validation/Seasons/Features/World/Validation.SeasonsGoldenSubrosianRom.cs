namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsGoldenSubrosianRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int group = 1, room = 0x69, stream = 0x6fd7, id = 0x30, subId = 0x25, slot = 3, page = 0xd300;
        const int unblocked = 0x0d, began = 0x67, globalFlags = 0xc6ca, secretIndex = 0xc6e6;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, textOption = 0xcba5;
        const int offer = 0x5312, explain = 0x5313, secret = 0x5314, thanks = 0x5315, refused = 0x5316, repeat = 0x5317;
        const int secretBuffer = 0xd478, symbolCount = 5, yes = 0, no = 1, waitUpdates = 20;
        const int attack = 1, up = 0x40, settle = 6, approach = 22;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var slots = s.Entities.InteractionSlots;
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(id, subId);
        var symbols = LinkedGameNpcDatabase.For(SeasonsGameContent.AssetRoot).SecretSymbols;
        s.Inventory.EquipA(0);
        s.Save.WriteField("wGameID", 0x34);
        s.Save.WriteField("wGameID", 0x12, 1);
        var nativeSave = s.Save.Copy();
        BraceletRom rom = null!;
        int tick = 0, initialFrame = 0;

        void Step(int count = 1, int keys = 0)
        {
            string[] buttons = keys == attack ? ["attack"] : [];
            app.Step(count, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
            {
                rom.UpdateLinkItems(initialFrame + ++tick, keys, interactions: true);
                string at = $"Seasons $1:$69 $30:$25 update {tick} batched={batched}";
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"{at} {field} ${actual:x}/ROM ${expected:x}, Link {s.Link.Position}.");
                var actor = slots.Resolve(slot) as SeasonsTalkNpcRoomEntity;
                Compare("slot", actor is { Finished: false } ? 1 : 0, rom[page + 0x40] != 0 ? 1 : 0);
                Compare("Link Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(0xd00a));
                Compare("layout", s.Room.GetMetatile(new(0x78, 0x18)), rom[0xcf17]);
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("Plen flag", s.Save.HasGlobalFlag(began) ? 1 : 0,
                    (rom.ReadNativeByte(globalFlags + began / 8) >> (began % 8)) & 1);
                Compare("secret index", s.Save.ReadField("wShortSecretIndex"), rom.ReadNativeByte(secretIndex));
                Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                if (actor is not { Finished: false }) return;
                Compare("draw flags", actor.Npc.NativeDrawFlags ?? -1, rom[page + 0x5a]);
                foreach (int offset in new[] { 0x44, 0x46, 0x4b, 0x4d, 0x5c, 0x66, 0x67, 0x70, 0x72, 0x73, 0x7e, 0x7f })
                    Compare($"+${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40, at, tileBase);
            });
        }

        void Enter(byte linked, bool temple, bool pickedFlower, bool revisit = false)
        {
            foreach (var save in new[] { s.Save, nativeSave })
            {
                save.SetLinkedGame(linked != 0);
                save.SetGlobalFlag(unblocked, temple);
                save.SetRoomFlag(group, room, 0x20, pickedFlower);
            }
            s.Memory.SetField("wIsLinkedGame", linked);
            s.LoadRoom(room, 0, group: group);
            Vector2 start = new(0x78, 0x38);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Up);
            var prior = rom;
            rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(nativeSave);
            if (revisit)
                foreach (int address in new[] { globalFlags + began / 8, secretIndex })
                    rom.SetNativeByte(address, prior.ReadNativeByte(address));
            rom.SetNativeByte(0xcc01, linked);
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.InitializeWalkingAnimation();
            rom.ParseObjectAddress(stream);
            FailIf(slots.Resolve(slot - 1) is not SeasonsBombFlowerRoomEntity || rom[0xd241] != 0x6f ||
                slots.Resolve(slot) is not SeasonsTalkNpcRoomEntity actor || actor.Npc.Record.Id != id ||
                actor.Npc.Record.SubId != subId || rom[page + 0x41] != id || rom[page + 0x42] != subId ||
                actor.ReadByte(0x44) != 0 || rom[page + 0x44] != 0,
                "Seasons $1:$69 must allocate $30:$25 after $6f:$00 before checking either gate.");
            FailIf(slots.Resolve(slot) is not INativeObjectGraphicsInitialization { PendingGraphicsHeader: 0x07 },
                "Seasons $30:$25 must request graphics $07 even when state zero will delete it.");
            tick = 0;
            initialFrame = s.FrameCounter;
            Step(settle);
            FailIf((rom[page + 0x40] != 0) != (linked != 0 && temple),
                $"Unexpected $30:$25 admission with linked={linked}, temple={temple}.");
            Step(approach, up);
            Step(settle);
        }

        void Text(int expected, int? choice = null)
        {
            for (int i = 0; i < waitUpdates && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                $"Seasons $30:$25 expected TX_{expected:x4} at {s.Link.Position}, got TX_{s.Dialogue.SourceTextId:x4}.");
            if (expected == secret)
            {
                string code = string.Concat(Enumerable.Range(0, symbolCount).Select(i => symbols[rom.Text(secretBuffer + i)]));
                FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(code)), $"TX_5314 missing ROM Plen secret '{code}'.");
            }
            Step();
            if (choice.HasValue)
            {
                s.Dialogue.SubmitChoiceForValidation(choice.Value);
                rom.SetNativeByte(textOption, (byte)choice.Value);
            }
            else s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
            Step(choice.HasValue ? waitUpdates : settle);
        }

        Enter(0, false, false);
        Enter(0, true, true);
        Enter(1, false, true); // collecting the flower alone does not unblock the temple.
        Enter(1, true, false);
        Enter(1, true, true);
        Step(keys: attack);
        Text(offer, no);
        Text(refused);
        FailIf(s.Save.HasGlobalFlag(began) || s.DisabledObjects != 0, "TX_5316 must release input without starting the Plen secret.");
        Step(keys: attack);
        Text(offer, yes);
        Text(explain, no);
        Text(repeat, yes);
        Text(secret, no);
        Text(secret, yes);
        Text(thanks);
        FailIf(!s.Save.HasGlobalFlag(began) || s.Save.ReadField("wShortSecretIndex") != 3 || s.DisabledObjects != 0,
            "TX_5315 must leave flag $67 and short secret $03 with control restored.");
        Step(keys: attack);
        Text(repeat, yes);
        Text(secret, yes);
        Text(thanks);
        Enter(1, true, true, revisit: true);
        Step(keys: attack);
        Text(repeat, yes);
        Text(secret, yes);
        Text(thanks);
    });
}
