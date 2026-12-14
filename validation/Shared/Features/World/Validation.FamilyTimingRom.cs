namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateFamilyTimingRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
        LoadValidationRoom(2, 0xea);
        CompareNaming(this);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            s.DebugTravel(3, 0x92);
            s.Link.WarpTo(new(80, 101));
            var app = new ApplicationValidationFixture(root);
            var rom = new DialogueRom(s.Save);
            rom[0xcc49] = 3;
            rom[0xcc4c] = 0x92;
            rom[0xd00d] = 80;
            rom[0xd00b] = 101;
            rom.AddNpc(2, 0xac, 0, 56, 88);
            int turned = 0;
            for (int tick = 1; tick <= 40; tick++)
            {
                app.Step(1, Vector2.Zero);
                rom.InitializeNpcInteractions();
                var actor = s.Entities.EntityAdapters<RunningBipinRoomEntity>().Single();
                var state = actor.Npc.NativeState!;
                const int at = 0xd340;
                int angle = rom[at + 9];
                if (angle == 8 && turned == 0) turned = tick;
                FailIf(rom[at + 1] != 0x28 || actor.Npc.Position.X != rom[at + 13] ||
                    state[0x49] != angle || state[0x7a] != rom[at + 0x3a],
                    $"Seasons Bipin $28:$00 update {tick}: X {actor.Npc.Position.X}/{rom[at+13]}, angle {state[0x49]}/{angle}, animation {state[0x7a]}/{rom[at+0x3a]}.");
            }
            FailIf(turned == 0 || turned >= 40, "Bipin never moved back to the right after crossing $28.");
            CompareNaming(root);
        }
        finally { root.Free(); }

        static void CompareNaming(GameRoot root)
        {
            var save = root._saveData;
            var memory = root._entities.RuntimeState;
            var app = new ApplicationValidationFixture(root);
            var link = root._scene.Player;
            var text = root._scene.Dialogue;
            var menu = root._gameplaySession!.Menus.KidName;
            link.WarpTo(new(120, 70));
            link.Face(Vector2I.Up);
            app.Step(4, Vector2.Zero);
            var script = root._entities.EntityAdapters<FamilyNpcRoomEntity>()
                .Single(slot => slot.Npc.Record.Id == InteractionId.Blossom).Script!;
            var rom = new DialogueRom(save);
            rom[0xd00d] = 120;
            rom[0xd00b] = 70;
            rom.AddNpc(2, 0x2b, 0, 120, 56);
            for (int i = 0; i < 4; i++) rom.InitializeNpcInteractions();
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            rom.AdvanceTalkInteractions(1, talk: true);
            app.Step(1, Vector2.Zero);
            int? opening = rom.AdvanceTalkInteractions(0);
            FailIf(opening != 0x4400 || text.SourceTextId != opening,
                $"{save.Game} Blossom opening TX_{text.SourceTextId:x4}/{opening:x4}.");
            // Dismiss TX_4400 at the same object boundary in both implementations.
            text.Close();
            rom[0xcba0] = 0;
            rom.AdvanceText(0, 0);
            app.Step(1, Vector2.Zero);
            rom.InitializeNpcInteractions();
            FailIf(!menu.IsActive || rom[0xcbcb] != 7 || script.Counter != rom[0xd246],
                $"{save.Game} Blossom menu {menu.IsActive}/{rom[0xcbcb]}, wait {script.Counter}/{rom[0xd246]}.");
            // Probe both sides of fadeinFromWhite. Only the second A may type a letter.
            // Start selects OK, then submits. Mode 2 writes the candidate next update.
            const int menuType = 0xcbcb, counter = 0xd246, kidName = 0xc609;
            const byte attack = 1, start = 8;
            bool confirmed = false, thanked = false;
            for (int tick = 1; tick <= 450; tick++)
            {
                bool choosing = rom.Active && rom[0xcba1] == 1 && rom.State == 2;
                byte keys = tick switch
                {
                    43 or 44 => attack,
                    46 or 47 => start,
                    _ when choosing || rom.Active && rom.State == 5 && tick % 2 == 0 => attack,
                    _ => 0
                };
                string[] buttons = keys == attack ? ["attack"] : keys == start ? ["inventory"] : [];
                app.Step(1, Vector2.Zero, buttons, buttons);
                int? opened = null;
                if (rom[menuType] != 0) rom.AdvanceKidNameMenu(keys);
                else opened = rom.AdvanceTalkInteractions(keys);
                string at = $"{save.Game} Blossom $2b:$00 update {tick}";
                FailIf(menu.IsActive != (rom[menuType] == 7) || script.Counter != rom[counter] ||
                    memory.ReadField("wTextInputResult") != rom[memory.FieldAddress("wTextInputResult")] ||
                    save.ReadField("wKidName") != rom[kidName] || save.ReadField("wKidName", 1) != rom[kidName + 1] ||
                    text.IsOpen != rom.Active || opened.HasValue && text.SourceTextId != opened,
                    $"{at}: menu {menu.IsActive}/{rom[menuType]}, wait {script.Counter}/{rom[counter]}, " +
                    $"name {save.ChildName}/${rom[kidName]:x2}, text {text.IsOpen}/{rom.Active} TX_{text.SourceTextId:x4}/{opened:x4}.");
                foreach (string field in new[] { "wChildStatus", "wNextChildStage", "wc6e2" })
                    FailIf(save.ReadField(field) != rom[memory.FieldAddress(field)],
                        $"{at}: {field} ${save.ReadField(field):x2}/${rom[memory.FieldAddress(field)]:x2}.");
                if (opened == 0x4407)
                {
                    FailIf(save.ChildName != "A" || save.ChildNamed || !text.ChoiceActive,
                        $"{at}: expected the pending name A in TX_4407.");
                    confirmed = true;
                }
                if (opened == 0x4408)
                {
                    thanked = true;
                    break;
                }
            }
            FailIf(!confirmed || !thanked || !save.ChildNamed,
                $"{save.Game}: Blossom did not complete TX_4407 -> TX_4408.");
        }
    }
}
