namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateBusinessScrubSalesRom()
    {
        InitializeCompletedIntroRoom(1, 0x81, clearEntities: false);
        CompareSale(this, OracleGame.Ages, group: 1, subId: 3, stock: 0xc6af, prompt: 0x4509, price: 30);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            root._seasonsGameplay!.DebugTravel(4, 0x33);
            CompareSale(root, OracleGame.Seasons, group: 4, subId: 9, stock: 0xc6aa, prompt: 0x450d, price: 30);
            root._saveData.WriteField("wEssencesObtained", 15);
            root._saveData.WriteField("wMooshState", 0x80);
            root._seasonsGameplay!.LoadRoom(0x2f, 0);
            CompareSale(root, OracleGame.Seasons, group: 0, subId: 6, stock: 0xc6a9, prompt: 0x4502, price: 50);
        }
        finally { root.Free(); }

        static void CompareSale(GameRoot root, OracleGame game, byte group, int subId, int stock, int prompt, int price)
        {
            bool ages = game == OracleGame.Ages;
            bool mtCucco = subId == 6, bombs = subId == 9;
            var app = new ApplicationValidationFixture(root);
            var inventory = root._inventory;
            var save = root._saveData;
            var text = root._scene.Dialogue;
            var player = root._scene.Player;
            var scrub = root._entities.EntityAdapters<BusinessScrubRoomEntity>().Single();
            inventory.AddRupees(65 - inventory.Rupees);
            if (bombs)
            {
                inventory.GiveTreasure(TreasureId.Bombs, 1);
                save.WriteField("wMaxBombs", 0x10);
                save.WriteField("wNumBombs", 0);
            }
            save.SetTextSpeed(4);
            text.MessageSpeed = 4;
            var start = mtCucco ? new Vector2(56, 74) : new Vector2(24, 68);
            player.WarpTo(start);
            player.Face(mtCucco ? Vector2I.Down : Vector2I.Up);
            var rom = new DialogueRom(save);
            app.Step(3, Vector2.Zero);
            rom[ages ? 0xcc2d : 0xcc49] = group;
            rom[0xd008] = (byte)(mtCucco ? 2 : 0);
            rom[0xd00b] = (byte)start.Y;
            rom[0xd00d] = (byte)start.X;
            rom.AddNpc(1, 0xce, subId, (int)start.X, mtCucco ? 88 : 56);
            rom.InitializeNpcInteractions(); // state 0 creates the bush and registers the A-button target.
            rom.InitializeNpcInteractions(); // state 1 emerges when Link is within $20.
            var sounds = root._sound.AttachPlayRequestAudit();
            int nativeCues = rom.Sounds.Count, tick = 0;
            int wallet = ages ? 0xc6ad : 0xc6a5;
            int Step(bool press = false, bool talk = false)
            {
                string[] buttons = press ? ["attack"] : [];
                app.Step(1, Vector2.Zero, buttons, buttons);
                int? opened = rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
                int active = text.IsOpen ? text.PrintingComplete ? 0x80 : 1 : 0;
                string at = $"{game} INTERAC $ce:${subId:x2} sale update {++tick}";
                FailIf(active != rom[0xcba0] || scrub.Talking != (rom[0xd144] == 2) ||
                    opened.HasValue && text.SourceTextId != opened,
                    $"{at}: textbox ${active:x2}/${rom[0xcba0]:x2}, talking {scrub.Talking}/state {rom[0xd144]}, text {text.SourceTextId:x4}/{opened:x4}.");
                int portCues = sounds.Requests.Count(cue => cue == SoundId.SndGetSeed);
                int romCues = rom.Sounds.Skip(nativeCues).Count(cue => cue == SoundId.SndGetSeed);
                FailIf(save.ReadWramByte(wallet) != rom[wallet] || save.ReadWramByte(wallet + 1) != rom[wallet + 1] ||
                    save.ReadWramByte(stock) != rom[stock] || portCues != romCues,
                    $"{at}: wallet ${save.ReadWramByte(wallet + 1):x2}{save.ReadWramByte(wallet):x2}/${rom.Word(wallet):x4}, " +
                    $"stock ${save.ReadWramByte(stock):x2}/${rom[stock]:x2}, SND_GETSEED requests {portCues}/{romCues}.");
                return opened ?? -1;
            }
            FailIf(Step(true, talk: true) != prompt || text.TextboxFlagsForValidation != 2 || rom[0xcbae] != 2,
                $"{game}: the Scrub must open non-exitable TX_{prompt:x4}.");
            // advance any preceding pages with A, then confirm the default Yes at the option cursor.
            while (tick < 450 && !(rom[0xcba1] == 1 && rom.State == 2))
                Step(rom.State == 5 && tick % 2 == 0);
            FailIf(tick >= 450 || !text.ChoiceCursorVisible, $"{game}: offer did not reach its choice cursor.");
            Step(true);
            FailIf(rom[0xcba0] != 0x80 || rom[0xcba5] != 0 || inventory.Rupees != 65,
                $"{game}: accepting must publish Yes and retain the prompt for the next object update.");
            FailIf(Step() != 0x4505 || inventory.Rupees != 65 - price || rom[stock] != (bombs ? 0x10 : 1) ||
                rom.Sounds.Skip(nativeCues).Count(cue => cue == SoundId.SndGetSeed) != (bombs ? 2 : 1),
                $"{game}: the purchase must replace the prompt with TX_4505 and grant the item for {price} rupees.");
            while (rom.Active && tick < 650) Step(tick % 4 == 0);
            FailIf(rom.Active || !scrub.Talking, $"{game}: the merchant must wait for the result textbox to close.");
            Step();
            FailIf(scrub.Talking || rom[0xd171] != 0 || rom[0xcba5] != 0xff ||
                scrub.Npc.CurrentScriptAnimationSource != scrub.Data.Animation(4),
                $"{game}: closing the result must release the merchant in animation $04.");
            text.ShowShopMessage(0x4505, "  Thank you!", DialogueScreenContext.Gameplay(player.Position.Y),
                choice: false, flags: 0x08, position: 1);
            FailIf(!text.IsOpen || text.ChoiceActive || text.TextboxFlagsForValidation != 0x08 || text.SourceTextId != 0x4505,
                $"{game}: positioning an ordinary shop message must retain its flags and open standard text.");
            text.Close();
        }
    }
}
