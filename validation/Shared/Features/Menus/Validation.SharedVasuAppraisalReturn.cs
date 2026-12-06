namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedVasuAppraisalReturn()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var menu = session.Menus.Rings;
                var inventory = session.Inventory;
                var dialogue = root._scene.Dialogue;
                var link = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var vasu = game == OracleGame.Ages ? root._roomEvents.Get<VasuShopEvent>() : root._seasonsGameplay!.Vasu;
                rooms.SaveData.SetTextSpeed(4);
                dialogue.MessageSpeed = rooms.SaveData.TextSpeed;
                rooms.SaveData.SetGlobalFlag(8);
                inventory.GiveTreasure(TreasureId.RingBox, 1);
                inventory.AddRupees(50 - inventory.Rupees);
                inventory.GiveUnappraisedRing(7);
                if (game == OracleGame.Ages) root.LoadDebugRoom(2, 0xee);
                else root._seasonsGameplay!.DebugTravel(3, 0x91);
                Vector2 counter = new(80, 64);
                link.WarpTo(counter);
                app.Step(8, Vector2.Up, batched: batched);
                app.Step(8, Vector2.Zero, batched: batched);
                void Step(bool pressA, Vector2 movement) =>
                    app.Step(1, movement, held: pressA ? ["attack"] : [], pressed: pressA ? ["attack"] : []);
                for (int tick = 0; tick < 200 && !menu.IsActive; tick++)
                    Step(tick % 8 == 0, Vector2.Zero);
                FailIf(!menu.IsActive || rooms.RuntimeState.ReadField("wDisabledObjects") != 1 || vasu.Counter != 10,
                    $"{game} Vasu must open the ring menu with mask $01 and arm wait 10.");

                // Both US ROMs: select at +80, confirm at +200, then pulse A every eight updates.
                app.Step(79, Vector2.Zero, batched: batched);
                Step(true, Vector2.Zero);
                app.Step(119, Vector2.Zero, batched: batched);
                for (int tick = 200; tick <= 416; tick++)
                {
                    Step(tick % 8 == 0, Vector2.Zero);
                    int pouch = tick < 201 ? 0x47 : tick < 250 ? 7 : 0xff;
                    FailIf(inventory.Rupees != (tick < 201 ? 50 : 30) || inventory.RingsAppraised != (tick < 201 ? 0 : 1) ||
                        inventory.UnappraisedRingAt(0) != pouch || inventory.HasAppraisedRing(7) != (tick >= 250),
                        $"{game} paid appraisal +{tick}: wallet, appraisal count, pouch or collection diverged.");
                    FailIf(menu.IsActive != (tick < 416) || session.Menus.Pause.IsLeased != (tick < 416) ||
                        vasu.Counter != (tick < 416 ? 10 : 9) || rooms.RuntimeState.ReadField("wDisabledObjects") != 1,
                        $"{game} paid appraisal +{tick}: menu, object mask or Vasu's wait diverged.");
                    if (tick == 201)
                        FailIf(!dialogue.IsOpen || !dialogue.CurrentMessage.Contains("Red Ring", StringComparison.Ordinal),
                            $"{game} must reveal Red Ring $07 on the debit update.");
                }

                // Menu release is +0. Hold Right and tap A on odd updates.
                for (int tick = 1; tick <= 20; tick++)
                {
                    Step(tick % 2 == 1, Vector2.Right);
                    if (tick <= 9)
                        FailIf(dialogue.IsOpen != (tick == 9) || tick == 9 && dialogue.SourceTextId != 0x3008,
                            $"{game} menu return +{tick}: expected farewell TX_3008 on +9.");
                    FailIf(rooms.RuntimeState.ReadField("wDisabledObjects") != (tick < 19 ? 1 : 0) ||
                        link.Position != (tick < 20 ? counter : counter + Vector2.Right),
                        $"{game} menu return +{tick}: mask {rooms.RuntimeState.ReadField("wDisabledObjects"):x2}, Link {link.Position}.");
                }
            });
    }
}
