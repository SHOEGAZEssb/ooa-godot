namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsGoronSecretRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int group = 5, room = 0xc8, stream = 0x6d96, id = 0x3b, subId = 7, slot = 4;
        const int page = 0xd400, enabled = 0x40, linkedGame = 0xcc01, vase = 5, began = 0x6c;
        const int globalFlags = 0xc6ca, secretIndex = 0xc6e6, secretBuffer = 0xd478, symbolCount = 5;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, textOption = 0xcba5;
        const int offer = 0x5330, secret = 0x5333, goodbye = 0x5334, refused = 0x5335;
        const int attack = 1, right = 0x10, yes = 0, no = 1, settle = 8, approach = 32, timeout = 40;
        const int visibleFlags = 0x5a, visibleBit = 0x80, choiceWait = 20;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var slots = s.Entities.InteractionSlots;
        var symbols = LinkedGameNpcDatabase.For(SeasonsGameContent.AssetRoot).SecretSymbols;
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(id, subId);
        s.Inventory.EquipA(0);
        s.Save.WriteField("wGameID", 0x34);
        s.Save.WriteField("wGameID", 0x12, 1);
        BraceletRom rom = null!;
        int tick = 0, initialFrame = 0;

        void Step(int count = 1, int keys = 0)
        {
            string[] buttons = keys == attack ? ["attack"] : [];
            app.Step(count, keys == right ? Vector2.Right : Vector2.Zero, buttons, buttons, batched, () =>
            {
                rom.UpdateLinkItems(initialFrame + ++tick, keys, interactions: true);
                string at = $"Seasons $5:$c8 $3b:$07 update {tick} batched={batched}";
                void Compare(string field, int actual, int expected) =>
                    FailIf(actual != expected, $"{at} {field} ${actual:x}/ROM ${expected:x}, Link {s.Link.Position}.");
                var actor = slots.Resolve(slot) as SeasonsTalkNpcRoomEntity;
                Compare("slot", actor is { Finished: false } ? 1 : 0, rom[page + enabled] != 0 ? 1 : 0);
                Compare("Link X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(0xd00c));
                Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                Compare("Elder flag", s.Save.HasGlobalFlag(began) ? 1 : 0,
                    (rom.ReadNativeByte(globalFlags + began / 8) >> (began % 8)) & 1);
                Compare("secret index", s.Save.ReadField("wShortSecretIndex"), rom.ReadNativeByte(secretIndex));
                Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                    rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                if (actor is not { Finished: false }) return;
                Compare("visible", actor.Npc.Visible ? visibleBit : 0, rom[page + visibleFlags] & visibleBit);
                foreach (int offset in new[] { 0x42, 0x43, 0x46, 0x4b, 0x4d, 0x66, 0x67, 0x70, 0x73 })
                    Compare($"+${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + enabled, at, tileBase);
            });
        }

        void Enter(byte linked, bool visible, bool revisit = false)
        {
            s.Memory.SetField("wIsLinkedGame", linked);
            s.LoadRoom(room, 0, group: group);
            Vector2 start = new(0x98, 0x88);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Right);
            var prior = rom;
            rom = new BraceletRom(s.Room, start, ObjectDirection.Right, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            if (revisit)
                foreach (int address in new[] { globalFlags + began / 8, secretIndex })
                    rom.SetNativeByte(address, prior.ReadNativeByte(address));
            rom.SetNativeByte(linkedGame, linked);
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.InitializeWalkingAnimation();
            rom.ParseObjectAddress(stream);
            FailIf(slots.Resolve(slot) is not SeasonsTalkNpcRoomEntity actor || actor.Npc.Record.Id != id ||
                actor.Npc.Record.SubId != subId || rom[page + 0x41] != id || rom[page + 0x42] != subId,
                "Seasons $5:$c8 must allocate $3b:$07 after $3b:$14 and $3b:$15.");
            tick = 0;
            initialFrame = s.FrameCounter;
            Step(settle);
            FailIf((rom[page + enabled] != 0) != visible, $"Seasons $3b:$07 unexpected visibility with linked={linked}.");
            Step(approach, right);
            Step(settle);
            if (!visible)
                FailIf(slots.Resolve(slot) != null || s.Link.Position.X < 0xb8,
                    $"Seasons $3b:$07 left a slot or blocked Link after deletion at {s.Link.Position}.");
        }

        void Text(int expected, int? choice = null)
        {
            for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                $"Seasons $3b:$07 expected TX_{expected:x4} at {s.Link.Position}, got TX_{s.Dialogue.SourceTextId:x4}.");
            if (expected == secret)
            {
                string code = string.Concat(Enumerable.Range(0, symbolCount).Select(i => symbols[rom.Text(secretBuffer + i)]));
                FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(code)),
                    $"Seasons TX_5333 missing ROM Elder secret '{code}'.");
            }
            Step();
            if (choice.HasValue)
            {
                s.Dialogue.SubmitChoiceForValidation(choice.Value);
                rom.SetNativeByte(textOption, (byte)choice.Value);
            }
            else s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
            if (choice.HasValue) Step(choiceWait);
        }

        s.Inventory.GiveTreasure(TreasureId.TradeItem, vase - 1);
        Enter(1, false);
        s.Inventory.GiveTreasure(TreasureId.TradeItem, vase);
        Enter(0, false);
        s.Inventory.LoseTreasure(TreasureId.TradeItem);
        Enter(1, false); // stale wTradeItem alone cannot heal Biggoron.
        s.Inventory.GiveTreasure(TreasureId.TradeItem, vase);
        Enter(1, true);
        Step(keys: attack);
        Text(offer, no);
        Text(refused);
        Step(settle);
        FailIf(s.Save.HasGlobalFlag(began) || s.DisabledObjects != 0, "TX_5335 must release input without beginning the secret.");
        Step(keys: attack);
        Text(offer, yes);
        Text(secret, no);
        Text(secret, yes);
        Text(goodbye);
        Step(settle);
        FailIf(!s.Save.HasGlobalFlag(began) || s.Save.ReadField("wShortSecretIndex") != 0x08 || s.DisabledObjects != 0,
            "TX_5334 must leave flag $6c and short secret $08 with control restored.");
        s.Inventory.GiveTreasure(TreasureId.TradeItem, vase + 1);
        Enter(1, true, revisit: true);
        Step(keys: attack);
        Text(offer, no);
        Text(refused);
        Step(settle);
    });
}
