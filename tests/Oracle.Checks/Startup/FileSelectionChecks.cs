using Oracle.Core;

internal static class FileSelectionChecks
{
    internal static void Verify()
    {
        var root = Path.Combine(Path.GetTempPath(), $"oracle-startup-{Guid.NewGuid():N}");
        try
        {
            foreach (var game in Enum.GetValues<Game>())
            {
                var files = new StartupSaveDirectory(root, game);
                var menu = new FileSelection(files);
                Check(files.Read(0) is null && files.Read(1) is null && files.Read(2) is null, "isolated empty save slots");
                Tap(FrontendInput.Down, FileMenuSound.Move);
                Tap(FrontendInput.Up, FileMenuSound.Move);
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Check(menu.Screen == FileSelectionScreen.NewFileOptions && menu.SelectedSlot == 0, "empty-slot options");
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Check(menu.Screen == FileSelectionScreen.Name, "name entry");
                Tap(FrontendInput.Right, FileMenuSound.Move);
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Tap(FrontendInput.B, FileMenuSound.Backspace);
                Tap(FrontendInput.Left, FileMenuSound.Move);

                // Same accepted native inputs as the pinned original cold boot/menu run.
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Check(menu.Name[0] == 'A' && menu.NameOffset == 1, "initial glyph and output cursor");
                Tap(FrontendInput.Start, FileMenuSound.Confirm);
                Check(menu.NameRow == FileSelection.NameOptionRow && menu.LowerChoice == 2, "Start focus on OK");
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Check(files.Read(0) is { Name: "A", MessageSpeed: 2 } && files.Read(1) is null, "create only exact requested slot");
                menu.Tick(FrontendInput.None);
                Check(menu.Screen == FileSelectionScreen.Files, "return to file list");

                var reopened = new StartupSaveDirectory(root, game);
                Check(reopened.Read(0) == new StartupFile("A", 2), "reopen exact persisted name and default speed");
                try
                {
                    reopened.Create(0, new("B", 2));
                    throw new InvalidDataException("Creation overwrote an occupied new-file slot.");
                }
                catch (IOException)
                {
                    Check(reopened.Read(0) == new StartupFile("A", 2), "occupied slot protection");
                }

                menu = new FileSelection(reopened);
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Check(menu.Screen == FileSelectionScreen.MessageSpeed && menu.MessageSpeed == 2, "original 1–5 speed prompt");
                Tap(FrontendInput.Right, FileMenuSound.Move);
                Tap(FrontendInput.B, FileMenuSound.None);
                Check(menu.Screen == FileSelectionScreen.Files && reopened.Read(0)?.MessageSpeed == 2,
                    "cancelled message speed must not persist");
                Tap(FrontendInput.A, FileMenuSound.Confirm);
                Tap(FrontendInput.Right, FileMenuSound.Move);
                menu.Tick(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.LaunchFade && menu.FadeUpdate == 0 &&
                    reopened.Read(0)?.MessageSpeed == 3, "confirm speed and begin fade");
                for (var tick = 1; tick <= 32; tick++)
                {
                    menu.Tick(FrontendInput.None);
                    Check(menu.FadeUpdate == tick && menu.LaunchRequested is null, "native fade before handoff");
                }
                menu.Tick(FrontendInput.None);
                Check(menu.LaunchRequested == new StartupFile("A", 3), "file-specific game launch");

                void Tap(FrontendInput key, FileMenuSound cue)
                {
                    menu.Tick(key);
                    Check(menu.Sound == cue, $"{key} cue");
                    menu.Tick(FrontendInput.None);
                    Check(menu.Sound == FileMenuSound.None, "cue clears on the next update");
                }

                void Check(bool success, string field)
                {
                    if (!success)
                        throw new InvalidDataException($"Native {game} file selection differs: {field}.");
                }
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
