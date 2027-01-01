namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsHoronShop()
    {
        ValidateSeasonsInteriorDoorway(0xe6, 0xa6, 0x45);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            void Step(int frames = 1) => app.Step(frames, Vector2.Zero);
            void Press(string button = "attack") => app.Step(1, Vector2.Zero, [button], [button]);
            HoronShopItem[] Stock() => s.Entities.EntityAdapters<HoronShopItem>().ToArray();
            HoronShopkeeper Keeper() => s.Entities.EntityAdapters<HoronShopkeeper>().Single();
            void Enter()
            {
                var rom = new DialogueRom(s.Save);
                rom[0xcc49] = 3;
                rom[0xcc4c] = 0xa6;
                rom[0xccea] = 2;
                rom[0xcc01] = s.Memory.ReadField("wIsLinkedGame");
                rom.AddNpc(1, 0x47, 1, 128, 40);
                rom.AddNpc(2, 0x47, 3, 104, 40);
                rom.AddNpc(3, 0x47, 4, 80, 40);
                // shopItemPopStackAndDeleteSelf ends the interaction pass early before the sword.
                for (int i = 0; i < 3; i++) rom.InitializeNpcInteractions();
                EnterSeasonsNpcRoom(s, 3, 0xa6);
                Step(6);
                var shelves = Enumerable.Range(1, 3).Select(i => 0xd040 + i * 0x100).Where(address => rom[address] != 0)
                    .Select(address => ((int)rom[address + 2], (int)rom[address + 0x0d])).ToArray();
                var actual = Stock().Select(slot => (slot.Item.Record.SubId, (int)slot.Item.Position.X)).ToArray();
                FailIf(!actual.SequenceEqual(shelves) || s.Save.ReadField("wBoughtShopItems2") != rom[0xc640],
                    $"Horon Shop stock [{string.Join(',', actual)}] vs ROM [{string.Join(',', shelves)}].");
                FailIf(!s.Rooms.InShop || Keeper().ReadByte(0x44) != 1, "Horon Shop must initialize the $46:$00 counter.");
            }
            void ExpectText(int id)
            {
                for (int i = 0; i < 120 && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != id,
                    $"Horon Shop expected TX_{id:x4}, saw TX_{s.Dialogue.SourceTextId:x4}, open={s.Dialogue.IsOpen}, keeper {Keeper().ReadByte(0x44)}, Link {s.Link.Position}, grab {s.Memory.ReadField("wLinkGrabState"):x2}.");
            }
            void Close()
            {
                s.Dialogue.Close();
                Step(12);
                FailIf(s.DisabledObjects != 0 || s.Memory.ReadField("wMenuDisabled") != 0 || s.Link.IsCarryingObject ||
                    s.Memory.ReadField("wLinkGrabState") != 0, "Horon Shop left Link or the menu locked after dialogue.");
            }
            void Talk(int id)
            {
                s.Link.SetScriptedPosition(new(68, 72));
                s.Link.Face(Vector2I.Left);
                Step();
                Press();
                ExpectText(id);
            }
            ShopItem Lift(int subId, string button = "attack")
            {
                var item = Stock().Single(slot => slot.Item.Record.SubId == subId).Item;
                s.Link.SetScriptedPosition(item.ShelfPosition + Vector2.Down * 16);
                s.Link.Face(Vector2I.Up);
                Step();
                Press(button);
                Step();
                FailIf(!item.Held || !s.Link.IsCarryingObject || s.Memory.ReadField("wLinkGrabState2") != 8,
                    $"Horon Shop $47:${subId:x2} failed to lift with {button}, Link {s.Link.Position}, grab {s.Memory.ReadField("wLinkGrabState"):x2}, item {item.Position}.");
                return item;
            }
            void Choose(int choice)
            {
                ChooseRosaOption(s, app, choice);
                Step(24);
            }

            Enter();
            FailIf(Stock().Length != 0, "Horon Shop must remove all stock before the sword.");
            Talk(0x0e28);
            Close();
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            Enter();
            FailIf(!Stock().Select(slot => slot.Item.Record.Price).SequenceEqual([10, 30, 20]),
                "Horon Shop expected hearts, shield and bombs with native prices.");
            Talk(0x0e00);
            Close();

            var bombs = Lift(4, "item");
            FailIf(ShopDigitColorCount(bombs) < 2 || s.Memory.ReadField("wTmpcec0", 3) != 0x20,
                "The Seasons price palette must be legible and grabbing the bombs must erase the price.");
            Press();
            Step(2);
            FailIf(bombs.Held || bombs.Position != bombs.ShelfPosition, "A must return a B-lifted item to its shelf.");
            Lift(4);
            for (int i = 0; i < 50 && s.Link.Position.Y < 72; i++) app.Step(1, Vector2.Down);
            for (int i = 0; i < 40 && s.Link.Position.X > 68; i++) app.Step(1, Vector2.Left);
            Step();
            FailIf(!bombs.Held || bombs.Position.X != s.Link.Position.Floor().X,
                $"The carried bombs must follow Link to the counter at {s.Link.Position}, saw {bombs.Position}.");
            Press();
            ExpectText(0x0e04);
            Choose(1);
            FailIf(s.Dialogue.IsOpen || bombs.Held || bombs.Position != bombs.ShelfPosition || s.Inventory.Rupees != 0,
                "Declining must return the bombs without charging Link.");
            Lift(4);
            Talk(0x0e04);
            Choose(0);
            ExpectText(0x0e06);
            Close();

            s.Inventory.AddRupees(20);
            Lift(1);
            Talk(0x0e02);
            Choose(0);
            ExpectText(0x0e05);
            Close();
            FailIf(s.Inventory.Rupees != 20, "Full hearts must prevent payment.");
            Lift(4);
            Talk(0x0e04);
            Choose(0);
            ExpectText(0x004d);
            FailIf(s.Inventory.Rupees != 0 || s.Inventory.Bombs != 0x10 || s.Memory.ReadField("wMenuDisabled") == 0,
                $"Expected 10 bombs for 20 Rupees, got {s.Inventory.Bombs:x2} and {s.Inventory.Rupees} Rupees.");
            var boughtSlot = Stock().Single(slot => ReferenceEquals(slot.Item, bombs));
            FailIf(s.Entities.InteractionSlots.IndexOf(boughtSlot) < 0,
                "Purchased stock must keep its slot until the reward text closes.");
            Close();
            FailIf(Stock().Length != 2 || s.Entities.InteractionSlots.IndexOf(boughtSlot) >= 0,
                "Purchased stock must release its physical interaction slot after the reward text.");
            Enter();
            Lift(4);
            s.Link.SetScriptedPosition(new(80, 106));
            Step();
            FailIf(s.Link.Position.Y != 105, "The shopkeeper must stop unpaid stock at Y=$69.");
            ExpectText(0x0e07);
            s.Dialogue.Close();
            Step(60);
            FailIf(!s.Link.IsCarryingObject || s.DisabledObjects != 0, "Theft warning must leave the item with Link.");
            Enter();
            foreach (bool member in new[] { false, true })
            {
                if (member)
                {
                    s.Inventory.GiveTreasure(SeasonsTreasureId.MembersCard, 0);
                    Enter();
                }
                s.Link.SetScriptedPosition(new(53, 96));
                ExpectText(member ? 0x0e0c : 0x0e01);
                s.Dialogue.Close();
                Step(40);
                FailIf(Keeper().ReadByte(0x7d) != (member ? 1 : 0) || s.DisabledObjects != 0,
                    "Horon Shop passage did not honor the Member's Card.");
            }
            s.Save.WriteField("wEssencesObtained", 2);
            Enter();
            FailIf(Stock()[0].Item.Record.SubId != 0x0d || Stock()[0].Item.Position.X != 132,
                "The second Essence must select the Strange Flute four pixels to the right.");
            s.Inventory.AddRupees(150);
            Lift(0x0d);
            Talk(0x0e1b);
            Choose(0);
            ExpectText(0x003b);
            FailIf(!s.Inventory.HasTreasure(TreasureId.Flute) || (s.Save.ReadField("wRickyState") & 0x20) == 0 ||
                s.Inventory.Rupees != 0, "Buying the Strange Flute must set Ricky's flag and charge 150 Rupees.");
            Close();
            Enter();
            FailIf(Stock()[0].Item.Record.SubId != 1, "The heart refill must return after the flute sale.");

            s.Save.SetLinkedGame(true);
            s.Memory.SetField("wIsLinkedGame", 1);
            Enter();
            s.Inventory.AddRupees(30);
            Lift(0x13);
            Talk(0x0e1d);
            Choose(0);
            ExpectText(0x004b);
            FailIf((s.Save.ReadField("wBoughtShopItems1") & 0x20) == 0 || s.Inventory.GashaSeeds != 1 ||
                s.Inventory.Rupees != 0, "The linked Gasha Seed must be a one-time purchase.");
            Close();
            Enter();
            s.Inventory.AddRupees(30);
            Lift(3);
            Talk(0x0e03);
            Choose(0);
            ExpectText(0x001f);
            FailIf(!s.Inventory.HasTreasure(TreasureId.Shield) || s.Inventory.Rupees != 0,
                "The Wooden Shield must replace the sold Gasha Seed.");
            Close();
            s.Save.WriteField("wShieldLevel", 2);
            Enter();
            s.Save.WriteField("wShieldLevel", 3);
            Enter();
            s.Inventory.AddRupees(80);
            Lift(0x12);
            Talk(0x0e2a);
            Choose(0);
            ExpectText(0x0e05);
            Close();
            FailIf(s.Inventory.Rupees != 80, "Owning a shield must prevent the mirror shield sale.");
        }
        finally { root.Free(); }
    }
}
