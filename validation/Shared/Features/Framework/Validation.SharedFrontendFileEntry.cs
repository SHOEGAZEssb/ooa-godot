using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private async Task ValidateSharedFrontendFileEntry()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var route in new[] { FileEntryRoute.Pregame, FileEntryRoute.Arrival, FileEntryRoute.Checkpoint })
        {
            ResetValidationInput();
            var root = new FrontendValidationRoot();
            var layer = new CanvasLayer { Layer = 100 };
            AddChild(layer);
            layer.AddChild(root);
            try
            {
                var selector = root.InitializeGameSelect(persistSaveData: true);
                var save = OracleSaveData.CreateStandardGame(game);
                save.SetLinkName("LINK");
                // bank1.initializeGame tests $21 before $3d (Ages) or $2a (Seasons).
                if (route != FileEntryRoute.Pregame) save.SetGlobalFlag(game == OracleGame.Ages ? 0x3d : 0x2a);
                if (route == FileEntryRoute.Checkpoint)
                {
                    save.SetGlobalFlag(0x21);
                    save.SetGlobalFlag(0x0a);
                    save.SetDeathRespawnPoint(game == OracleGame.Ages ? 0 : 4, game == OracleGame.Ages ? 0x45 : 0x05, 0, 2, 0x48, 0x78);
                }
                bool carry = route != FileEntryRoute.Pregame;
                save.WriteField("wPlaytimeCounter", (byte)(carry ? 0xff : 0x7e));
                root.SeedFileSlot(0, save);
                selector.RequestPointerSelection(game, true);
                root.Step(1, false);
                root.CompleteBootLoading();
                if (route == FileEntryRoute.Pregame)
                {
                    var intro = root._frontendIntro!;
                    root.Step(1, false, "inventory");
                    FailIf(intro.Stage != FrontendIntroStage.Capcom, $"{game}: cold logo accepted Start.");
                    var seen = new HashSet<FrontendIntroStage>();
                    for (int tick = 0; tick < 5000 && intro.Stage != FrontendIntroStage.Title; tick++)
                    {
                        if (seen.Add(intro.Stage) &&
                            intro.Stage is FrontendIntroStage.Horse or FrontendIntroStage.Temple or FrontendIntroStage.PreTitle)
                        {
                            root.Step(128, false);
                            await CaptureSeasonsOpeningScreen($"{game}-attract-{intro.Stage}", root.GetViewport());
                        }
                        if (game == OracleGame.Seasons && intro.Stage == FrontendIntroStage.Horse &&
                            ((intro.State == 1 && intro.Counter == 210) || (intro.State == 2 && intro.Counter == 160)))
                            await CaptureSeasonsOpeningScreen($"Seasons-rider-{intro.State}", root.GetViewport());
                        root.Step(1, false);
                    }
                    FailIf(!seen.Contains(FrontendIntroStage.Horse) || !seen.Contains(FrontendIntroStage.Temple) ||
                        !seen.Contains(FrontendIntroStage.PreTitle) || intro.Stage != FrontendIntroStage.Title ||
                        intro.Counter != 0x0960, $"{game}: attract did not reach the native title counter.");
                    await CaptureSeasonsOpeningScreen($"{game}-title", root.GetViewport());
                    int calls = root._random.Calls;
                    root.Step(0x0960, false);
                    FailIf(intro.State != 2 || intro.Counter != 0 || root._random.Calls != calls + 0x0960,
                        $"{game}: title timeout or RNG diverged.");
                    root.Step(32, false);
                    FailIf(intro.Stage != FrontendIntroStage.Restart, $"{game}: idle fade did not retire the title.");
                    root.Step(2, false);
                    FailIf(intro.Stage != FrontendIntroStage.Capcom, $"{game}: warm restart missed the logo.");
                }
                root.SkipCinematicToTitle(false);
                root.Step(1, false);
                root.Step(1, false, "inventory");
                root.Step(32, false);
                FailIf(root._mainMenu?.CurrentPage != Page.FileSelect, $"{game}: Start did not open file select.");
                root.Step(1, false, "inventory");
                FailIf(root._mainMenu?.CurrentPage != Page.FileSelect,
                    $"{game}: fileSelectMode0 must ignore Start on the initialization poll.");
                root.Step(1, false, "attack");
                root.Step(1, false);
                root.Step(1, false, "attack");
                root.Step(32, false);
                if (route == FileEntryRoute.Checkpoint)
                {
                    if (game == OracleGame.Ages) root.CompleteSavedGameLoading(false);
                    FailIf(root._saveData.ReadField("wPlaytimeCounter") != 0xff ||
                        root._saveData.ReadField("wPlaytimeCounter", 1) != 0,
                        $"{game}: checkpoint construction must not increment saved playtime.");
                    root.Step(1, false); // mainThreadStart selects initializeGame.
                    FailIf(root._runtimeState.FrameCounter != 0,
                        $"{game}: initializeGame must clear the live counter after the saved carry.");
                }
                FailIf(root._saveData.ReadField("wPlaytimeCounter") != (carry ? 0 : 0x7f) ||
                    root._saveData.ReadField("wPlaytimeCounter", 1) != (carry ? 1 : 0),
                    $"{game} {route}: selected-file handoff missed the first main-thread carry.");
                if (route == FileEntryRoute.Pregame)
                    FailIf(root._runtimeState.FrameCounter != 0, $"{game}: initializeGame must clear $cc00 after incrementing playtime.");
                if (game == OracleGame.Seasons)
                {
                    var expected = route switch {
                        FileEntryRoute.Pregame => SeasonsOpeningPhase.Pregame,
                        FileEntryRoute.Arrival => SeasonsOpeningPhase.Arrival,
                        _ => SeasonsOpeningPhase.Complete
                    };
                    FailIf(root._seasonsGameplay?.Phase != expected, $"Seasons {route}: expected {expected}.");
                }
                else if (route == FileEntryRoute.Arrival)
                    FailIf(root._arrival is null, "Ages $3d: selected file skipped its arrival.");
                else if (route == FileEntryRoute.Pregame)
                    FailIf(!root.GetChildren().OfType<NewGameIntroScreen>().Any(n => n.Visible),
                        "Ages: new file missed pregame.");
                else
                {
                    root.CompleteSavedGameLoading(false);
                    FailIf(root._rooms.CurrentRoom.Id != 0x45 || root._arrival is not null,
                        "Ages $21+$3d: checkpoint lost precedence over arrival.");
                }
                if (route == FileEntryRoute.Checkpoint && game == OracleGame.Seasons)
                {
                    var session = root._seasonsGameplay!;
                    root.Step(8, false);
                    FailIf(session.Opening is not null || session.HasNode("DinOpening") || session.Rooms.ActiveGroup != 4 || session.RoomId != 0x05 ||
                        !ReferenceEquals(session.Engine, root._gameplaySession),
                        "A dungeon checkpoint must run ordinary Seasons gameplay without constructing Din's event.");
                }
                if (route == FileEntryRoute.Arrival)
                {
                    var rooms = root._gameplaySession!.Rooms;
                    bool Visited() => rooms.HasVisited(rooms.ActiveGroup, rooms.CurrentRoom.Id);
                    int Disabled() => rooms.RuntimeState.ReadField("wDisabledObjects");
                    FailIf(Visited() || Disabled() != 0, $"{game}: arrival published the visit or disable mask on entry.");
                    root.Step(64, false);
                    FailIf(Visited() || Disabled() != 0, $"{game}: arrival armed the mask before the fade completed.");
                    root.Step(1, false);
                    FailIf(Visited() || Disabled() != 0x81, $"{game}: the wave must start with disable mask $81.");
                    root.Step(128, false);
                    FailIf(Visited() || rooms.SaveData.HasGlobalFlag(0x21) ||
                        Disabled() != (game == OracleGame.Seasons ? 0 : 0x81),
                        $"{game}: slow-fall landing or deferred initializeRoom diverged.");
                    root.Step(1, false);
                    FailIf(Visited() || !rooms.SaveData.HasGlobalFlag(0x21) || Disabled() != 0,
                        $"{game}: initializeRoom must precede the visit write.");
                    var session = root._gameplaySession!;
                    if (session.ObjectPassSuspended)
                    {
                        // Finish the initializeRoom object's native pass if its
                        // cold graphic upload is still pending. This does not
                        // count as the following cutscene00 visit.
                        byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                        for (int continuation = 0; session.ObjectPassSuspended && continuation < ObjectSlotPool.Capacity; continuation++)
                        {
                            root.Step(1, false);
                            FailIf(rooms.SaveData.ReadField("wPlaytimeCounter") != playtime,
                                $"{game}: arrival continuation advanced playtime.");
                        }
                        FailIf(session.ObjectPassSuspended || Visited(),
                            $"{game}: initializeRoom continuation must finish before the distinct visit update.");
                    }
                    new ApplicationValidationFixture(root).StepLogicalUpdates(1, Vector2.Zero);
                    FailIf(!Visited(), $"{game}: cutscene00 omitted the visit after the object update.");
                }
                if (game == OracleGame.Ages) root.CompleteScenePreload();
            }
            finally { layer.Free(); ResetValidationInput(); }
        }
    }
}
