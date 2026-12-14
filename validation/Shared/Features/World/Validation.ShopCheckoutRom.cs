namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateShopCheckoutRom()
    {
        InitializeCompletedIntroRoom(2, 0x5e, clearEntities: false);
        CompareShop(this);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            root._inventory.GiveTreasure(TreasureId.Sword, 1);
            EnterSeasonsNpcRoom(root._seasonsGameplay!, 3, 0xa6);
            CompareShop(root);
        }
        finally { root.Free(); }

        static void CompareShop(GameRoot root)
        {
            var save = root._saveData;
            bool ages = save.Game == OracleGame.Ages;
            var app = new ApplicationValidationFixture(root);
            var inventory = root._inventory;
            var link = root._scene.Player;
            var text = root._scene.Dialogue;
            var memory = root._entities.RuntimeState;
            save.SetTextSpeed(4);
            text.MessageSpeed = 4;
            app.Step(6, Vector2.Zero);
            // Include the overlap to exercise the script's price-before-capacity order.
            foreach (var (full, rupees) in new[] { (true, 20), (false, 0), (true, 0) })
            {
                bool expectContinuation = rupees != 0;
                inventory.RefillHealth();
                if (!full) inventory.ApplyDamage(4);
                inventory.AddRupees(rupees - inventory.Rupees);
                var item = root._entities.Entities<ShopItem>().Single(i => i.Record.SubId == 1);
                link.SetScriptedPosition(item.ShelfPosition + Vector2.Down * 16);
                link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(1, Vector2.Zero);
                FailIf(!item.Held, $"{save.Game}: could not lift $47:$01.");
                int x = ages ? 108 : 68, y = ages ? 88 : 72;
                link.SetScriptedPosition(new(x, y));
                link.Face(ages ? Vector2I.Right : Vector2I.Left);
                app.Step(1, Vector2.Zero);
                var rom = new DialogueRom(save);
                rom[memory.FieldAddress("wActiveGroup")] = ages ? (byte)2 : (byte)3;
                rom[memory.FieldAddress("wActiveRoom")] = ages ? (byte)0x5e : (byte)0xa6;
                rom[memory.FieldAddress("wInShop")] = 2;
                rom[0xd00d] = (byte)x;
                rom[0xd00b] = (byte)y;
                rom[0xd008] = ages ? (byte)1 : (byte)3;
                // Stage the lifted $47 at the counter. The ROM owns the A-button
                // probe, keeper, item slot, script and textbox from here on.
                rom.AddNpc(2, 0x47, 1, 128, 40);
                rom.AddNpc(5, 0x46, 0, ages ? 136 : 40, y);
                rom.InitializeNpcInteractions();
                rom[0xd244] = 2;
                rom[0xd24d] = (byte)x;
                rom[0xd24b] = (byte)y;
                rom[0xd018] = 0x40;
                rom[0xd019] = 0xd2;
                rom[memory.FieldAddress("wLinkGrabState")] = 0x83;
                rom.InitializeNpcInteractions();
                int tick = 0;
                bool prompt = false, refusal = false;
                int disabled = memory.FieldAddress("wDisabledObjects");
                int grab = memory.FieldAddress("wLinkGrabState");
                int wallet = memory.FieldAddress("wNumRupees");
                void Step(bool press = false, bool talk = false)
                {
                    tick++;
                    string[] keys = press ? ["attack"] : [];
                    app.Step(1, Vector2.Zero, keys, keys);
                    var opened = rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
                    int active = text.IsOpen ? text.PrintingComplete ? 0x80 : 1 : 0;
                    string at = $"{save.Game} $46:$00 full={full}, rupees={rupees}, update {tick}";
                    if (opened == 0x0e02) prompt = true;
                    // TX_0e06 starts a fresh thread. TX_0e05 is selected by
                    // textOptionCode@state03 using command $08/$0f and wcbad.
                    bool continuation = rom[0xcba1] == 1 && rom.State == 4;
                    if (continuation || opened == 0x0e06)
                    {
                        refusal = true;
                        FailIf(continuation != expectContinuation || continuation && (rom[0xcbad] != 2 || rom.Word(0xcba2) != 0x1205),
                            $"{at}: unexpected native continuation TX_{rom.Word(0xcba2)-0x400:x4}.");
                    }
                    int expectedText = refusal ? (expectContinuation ? 0x0e05 : 0x0e06) : 0x0e02;
                    bool carried = rom[grab] != 0;
                    bool onShelf = rom[0xd244] == 1;
                    FailIf(active != rom[0xcba0] || rom.Active && text.SourceTextId != expectedText ||
                        (rom[0xcba1] == 1 && rom.State == 2) != (text.ChoiceCursorVisible && active == 1) ||
                        memory.ReadField("wDisabledObjects") != rom[disabled] || memory.ReadField("wMenuDisabled") != rom[0xcc02] ||
                        tick >= 2 && memory.ReadField("wcbad") != rom[0xcbad] ||
                        item.Held != carried || link.IsCarryingObject != carried ||
                        (item.Position == item.ShelfPosition) != onShelf || item.Position.X != rom[0xd24d] ||
                        save.ReadWramByte(wallet) != rom[wallet] || save.ReadWramByte(wallet + 1) != rom[wallet + 1],
                        $"{at}: textbox ${active:x2}/${rom[0xcba0]:x2} TX_{text.SourceTextId:x4}/{expectedText:x4}, " +
                        $"cursor {text.ChoiceCursorVisible}/{rom[0xcba1]}:{rom.State}, lock ${memory.ReadField("wDisabledObjects"):x2}/${rom[disabled]:x2}, " +
                        $"held {item.Held}/{carried}, XY {item.Position}, native X {rom[0xd24d]} state ${rom[0xd244]:x2}.");
                }
                Step(true, true);
                while (tick < 150 && !(rom[0xcba1] == 1 && rom.State == 2)) Step(tick % 4 == 0);
                FailIf(tick >= 150, $"{save.Game} no native shop cursor.");
                Step(true);
                while (tick < 220 && (rom.Active || rom[0xd244] != 1))
                    Step(rom.State == 0x0f && tick % 4 == 0);
                Step();
                FailIf(!prompt || !refusal || rom.Active || rom[disabled] != 0 || rom[0xd244] != 1 ||
                    item.Position != item.ShelfPosition || inventory.Rupees != rupees,
                    $"{save.Game}: $47:$01 refusal did not complete without charging Link.");
            }
        }
    }
}
