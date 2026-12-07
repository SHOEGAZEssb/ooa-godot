namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateBusinessScrubSalesRom()
    {
        InitializeCompletedIntroRoom(1, 0x81, clearEntities: false);
        CompareSale(this, OracleGame.Ages);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            root._seasonsGameplay!.DebugTravel(4, 0x33);
            CompareSale(root, OracleGame.Seasons);
        }
        finally { root.Free(); }

        static void CompareSale(GameRoot root, OracleGame game)
        {
            bool ages = game == OracleGame.Ages;
            var app = new ApplicationValidationFixture(root);
            var inventory = root._inventory;
            var save = root._saveData;
            var text = root._scene.Dialogue;
            var player = root._scene.Player;
            var scrub = root._entities.EntityAdapters<BusinessScrubRoomEntity>().Single();
            inventory.AddRupees(65 - inventory.Rupees);
            if (!ages)
            {
                inventory.GiveTreasure(TreasureId.Bombs, 1);
                save.WriteField("wMaxBombs", 0x10);
                save.WriteField("wNumBombs", 0);
            }
            save.SetTextSpeed(4);
            text.MessageSpeed = 4;
            player.WarpTo(new(24, 68));
            player.Face(Vector2I.Up);
            app.Step(3, Vector2.Zero);
            var rom = new DialogueRom(save);
            rom[ages ? 0xcc2d : 0xcc49] = (byte)(ages ? 1 : 4);
            rom[0xd00b] = 68;
            rom[0xd00d] = 24;
            rom.AddNpc(1, 0xce, ages ? 3 : 9, 24, 56);
            rom.InitializeNpcInteractions(); // State 0 creates the bush and registers the A-button target.
            rom.InitializeNpcInteractions(); // State 1 emerges when Link is within $20.
            var sounds = root._sound.AttachPlayRequestAudit();
            int nativeCues = rom.Sounds.Count, tick = 0;
            int wallet = ages ? 0xc6ad : 0xc6a5, stock = ages ? 0xc6af : 0xc6aa;
            int Step(bool press = false, bool talk = false)
            {
                string[] buttons = press ? ["attack"] : [];
                app.Step(1, Vector2.Zero, buttons, buttons);
                int? opened = rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
                int active = text.IsOpen ? text.PrintingComplete ? 0x80 : 1 : 0;
                string at = $"{game} INTERAC $ce sale update {++tick}";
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
            int prompt = ages ? 0x4509 : 0x450d;
            FailIf(Step(true, talk: true) != prompt || text.TextboxFlagsForValidation != 2 || rom[0xcbae] != 2,
                $"{game}: the Scrub must open non-exitable TX_{prompt:x4}.");
            // Advance any preceding pages with A, then confirm the default Yes at the option cursor.
            while (tick < 450 && !(rom[0xcba1] == 1 && rom.State == 2))
                Step(rom.State == 5 && tick % 2 == 0);
            FailIf(tick >= 450 || !text.ChoiceCursorVisible, $"{game}: offer did not reach its choice cursor.");
            Step(true);
            FailIf(rom[0xcba0] != 0x80 || rom[0xcba5] != 0 || inventory.Rupees != 65,
                $"{game}: accepting must publish Yes and retain the prompt for the next object update.");
            FailIf(Step() != 0x4505 || inventory.Rupees != 35 || rom[stock] != (ages ? 1 : 0x10) ||
                rom.Sounds.Skip(nativeCues).Count(cue => cue == SoundId.SndGetSeed) != (ages ? 1 : 2),
                $"{game}: the purchase must replace the prompt with TX_4505 and grant the item for 30 rupees.");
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
