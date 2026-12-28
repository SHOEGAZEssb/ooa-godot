namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGetRandomBitsRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
        CheckFamily(this, () => LoadValidationRoom(2, 0xeb), 0x4cde, 0x562d);
        var root = StartSeasonsAfterImpa(false);
        try { CheckFamily(root, () => root._seasonsGameplay!.DebugTravel(3, 0x93), 0x53ab, 0x5b82); }
        finally { root.Free(); }

        static void CheckFamily(GameRoot game, Action enter, int bipinEntry, int arboristEntry)
        {
            // bipinSayRandomTip and childScript_stage9_arborist@showTip use different text banks.
            var save = game._saveData;
            save.WriteField("wChildStage", 1);
            save.WriteField("wNextChildStage", 1);
            enter();
            CompareTips(game, bipinEntry, 0x28, 1, 0, 0x4302, 0x4309);

            save.WriteField("wChildStage", 9);
            save.WriteField("wNextChildStage", 9);
            save.WriteField("wChildPersonality", 2);
            enter();
            CompareTips(game, arboristEntry, 0x35, 5, 0x14, 0x4804, 0x4805);
        }

        static void CompareTips(GameRoot game, int tipEntry, int id, int subId, byte var03, int greetingId, int firstTip)
        {
            const int scriptPtr = 0xd258, textId = 0xd272, rng1 = 0xff94, rng2 = 0xff95;
            var app = new ApplicationValidationFixture(game);
            var link = game._scene.Player;
            var dialogue = game._scene.Dialogue;
            var random = game._entities.Random;
            app.Step(6, Vector2.Zero);
            var actor = game._entities.EntityAdapters<FamilyActorRoomEntity>()
                .Single(slot => slot.Npc.Record.Id == id && slot.Npc.Record.SubId == subId);
            var script = actor.Script!;
            link.WarpTo(actor.Npc.Position + Vector2.Down * 14);
            link.Face(Vector2I.Up);
            var rom = new DialogueRom(game._saveData);
            rom[0xd00d] = (byte)link.Position.X;
            rom[0xd00b] = (byte)link.Position.Y;
            rom.AddNpc(2, id, subId, (int)actor.Npc.Position.X, (int)actor.Npc.Position.Y);
            rom[0xd243] = var03;
            for (int i = 0; i < 6; i++) rom.InitializeNpcInteractions();

            // The second draw must replace the previous tip's low byte even when the result is zero.
            foreach (byte low in new byte[] { 0x24, 0x25 })
            {
                var seed = random.CaptureState() with { Rng1 = low, Rng2 = 1 };
                random.RestoreState(seed);
                rom[rng1] = seed.Rng1;
                rom[rng2] = seed.Rng2;
                int before = rom.RandomCalls;
                int highRow = -1, highTick = -1, drawTick = -1, shownTick = -1;
                for (int tick = 0; tick < 60; tick++)
                {
                    if (tick == 0) rom[0xd271] = 1;
                    string[] buttons = tick == 0 ? ["attack"] : [];
                    app.Step(1, Vector2.Zero, buttons, buttons);
                    rom.InitializeNpcInteractions();
                    var state = random.CaptureState();
                    int pc = rom.Word(scriptPtr), draws = rom.RandomCalls - before;
                    string at = $"{game._saveData.Game} family ${id:x2}:${subId:x2} update {tick}, PC ${pc:x4}";
                    FailIf(state.Calls - seed.Calls != draws || state.Rng1 != rom[rng1] || state.Rng2 != rom[rng2] ||
                        script.LoadedTextId != rom.Word(textId) || dialogue.IsOpen != rom.Active ||
                        rom.Active && dialogue.SourceTextId != rom.Word(0xcba2) - 0x400,
                        $"{at} draws {state.Calls - seed.Calls}/{draws}, text byte pair ${script.LoadedTextId:x4}/${rom.Word(textId):x4}, " +
                        $"open {dialogue.IsOpen}/{rom.Active}, row {script.CurrentCommandIndex}.");
                    if (pc == tipEntry + 3) // $8e wrote Interaction.textID+1
                    {
                        highTick = tick;
                        highRow = script.CurrentCommandIndex;
                        FailIf(draws != 0, $"{at} consumed RNG before $93.");
                    }
                    if (pc == tipEntry + 6) // $93 wrote Interaction.textID and returned without carry
                    {
                        drawTick = tick;
                        FailIf(draws != 1 || script.CurrentCommandIndex != highRow + 1 || rom.Active,
                            $"{at} must yield before addobjectbyte and showloadedtext.");
                    }
                    if (!rom.Active) continue;
                    bool greeting = dialogue.SourceTextId == greetingId;
                    if (!greeting) shownTick = tick;
                    // Supply completion of the greeting and tip to both object passes.
                    dialogue.Close();
                    rom[0xcba0] = 0;
                    if (!greeting) break;
                }
                FailIf(highTick < 0 || drawTick != highTick + 1 || shownTick != drawTick + 1 ||
                    random.Calls != seed.Calls + 1 || script.LoadedTextId != firstTip + (rom[rng1] & 7),
                    $"{game._saveData.Game} family ${id:x2} expected consecutive bank, random and tip updates, got {highTick}/{drawTick}/{shownTick}.");
                for (int i = 0; i < 6; i++)
                {
                    app.Step(1, Vector2.Zero);
                    rom.InitializeNpcInteractions();
                }
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGoronRandomLayoutRom()
    {
        const int runScript = 0x2552, layoutEntry = 0x7052, scriptPtr = 0xd258, var3d = 0xd27d;
        const int rng1 = 0xff94, rng2 = 0xff95;
        foreach (byte low in new byte[] { 0x24, 0x25 })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(3, 0x3e);
            StepGameplayUpdates(4, Vector2.Zero);
            var host = _roomEvents.Get<GoronCaveEvent>().Actors.Single();
            var layout = host.Database.Commands.OfType<CutsceneGetRandomBitsCommand>()
                .Single(c => c.Source.Script == "goron_bigBang_loadMinigameLayout");
            _inventory.GiveTreasure(TreasureId.Goronade, 0);
            ApproachGoronFromFloor(host);
            StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
            for (int i = 0; i < 1600 && host.CommandIndex != layout.Source.CommandIndex; i++)
                AdvanceGoronDialogue(1);
            FailIf(host.CommandIndex != layout.Source.CommandIndex, "Ages $66:$0b did not call the Big Bang layout script.");

            // Start the ROM at the same goron_bigBang_loadMinigameLayout call boundary.
            var rom = new LinkCollisionRom(bankedStack: true);
            rom[0xffae] = 0x40;
            rom[0xffaf] = 0xd2;
            rom[0xd240] = 1;
            rom.Word(scriptPtr, layoutEntry);
            var seed = _entities.Random.CaptureState() with { Rng1 = low, Rng2 = 1 };
            _entities.Random.RestoreState(seed);
            rom[rng1] = seed.Rng1;
            rom[rng2] = seed.Rng2;
            var room = _rooms.CurrentRoom;
            var top = Enumerable.Range(0, 24).Select(i => 0x11 + i / 8 * 16 + i % 8).ToArray();
            foreach (int p in top) rom[0xcf00 + p] = (byte)room.GetMetatile(PackedPosition(p));
            for (int tick = 1; tick <= 2; tick++)
            {
                StepGameplayUpdates(1, Vector2.Zero);
                rom.Call(runScript, bank: 1, objectPage: 0xd2);
                var state = _entities.Random.CaptureState();
                FailIf(state.Calls - seed.Calls != 1 || rom.RandomUpdates != 1 ||
                    state.Rng1 != rom[rng1] || state.Rng2 != rom[rng2] ||
                    host.ReadMemory("Interaction.var3d") != rom[var3d] ||
                    tick == 1 && (rom.Word(scriptPtr) != layoutEntry + 3 ||
                        host.CommandIndex != layout.Source.CommandIndex + 1) ||
                    tick == 2 && (rom[0xd246] != 8 || host.Counter != rom[0xd246]) ||
                    top.Any(p => room.GetMetatile(PackedPosition(p)) != rom[0xcf00 + p]),
                    $"Ages $66:$0b layout update {tick}, var3d {host.ReadMemory("Interaction.var3d")}/{rom[var3d]}, " +
                    $"wait {host.Counter}/{rom[0xd246]}, PC ${rom.Word(scriptPtr):x4}, draws {state.Calls - seed.Calls}/{rom.RandomUpdates}.");
            }
        }
    }
}
