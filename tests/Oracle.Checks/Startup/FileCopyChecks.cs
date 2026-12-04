using Oracle.Core;

internal static class FileCopyChecks
{
    internal static void Verify()
    {
        var root = Directory.CreateTempSubdirectory("oracle-copy-");
        try
        {
            foreach (var game in Enum.GetValues<Game>())
            {
                var files = new StartupSaveDirectory(root.FullName, game);
                files.Create(0, new("Al", 3));
                files.Create(1, new("B", 2));
                var inventory = new ItemInventory();
                inventory.Grant(InventoryItem.Sword, 1);
                var progress = new GameplayProgress(game, GameplayProgress.OpeningResume(game),
                    [GameplayProgress.OpeningStoryComplete], [new(new(0, 0x31), 0x18, false)], inventory.Snapshot(),
                    new DungeonInventory().Snapshot(), [], new(42, 8, 12, 0, 0, 0, 0, 0, 0, SatchelSeed.Ember, false, 0));
                files.SaveProgress(0, progress);
                var before = Snapshot(game);
                var menu = new FileSelection(files);

                OpenCopy();
                Check(menu.Selection == 3, "the native source cursor starts on Quit");
                Tap(FrontendInput.Up);
                Check(menu.Selection == 2, "up wraps from Quit to the third slot");
                Tap(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.CopySource, "empty source rejected");
                Tap(FrontendInput.Up);
                Tap(FrontendInput.Up);
                Tap(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.CopyTarget && menu.CopySourceSlot == 0 && menu.Selection == 1,
                    "choose the first target distinct from source");
                Tap(FrontendInput.Up);
                Check(menu.Selection == 3, "skip the source when moving up");
                Tap(FrontendInput.Down);
                Check(menu.Selection == 1, "skip the source when wrapping down");
                Tap(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.CopyConfirm && menu.LowerChoice == 0, "Quit is the safe default");
                Tap(FrontendInput.B);
                Check(menu.Screen == FileSelectionScreen.CopyTarget && menu.Selection == 1, "B restores the prior target");
                Tap(FrontendInput.A);
                Tap(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.Files, "Quit goes back to file list");
                Check(Snapshot(game).SequenceEqual(before), "viewing or cancelling writes nothing");

                OpenCopy();
                Tap(FrontendInput.Down);
                Tap(FrontendInput.A);
                Tap(FrontendInput.A);
                Tap(FrontendInput.Right);
                menu.Tick(FrontendInput.A);
                Check(menu.CopiedSlots == (0, 1), "explicit Copy commits exactly the selected target");
                menu.Tick(FrontendInput.None);
                Check(menu.Screen == FileSelectionScreen.Files && menu.FileAt(1) == files.Read(0), "refresh the copied row");
                var reload = new StartupSaveDirectory(root.FullName, game);
                Check(reload.Read(1) == new StartupFile("Al", 3) &&
                      reload.ReadProgress(1)?.Encode().SequenceEqual(progress.Encode()) == true, "profile and complete checkpoint reload");
                Check(reload.Read(2) is null && Snapshot(game)[0] == before[0], "the source and other slot did not change");
                Reject(() => files.PrepareCopy(0, 0));
                Reject(() => files.PrepareCopy(2, 1));

                var staleSource = files.PrepareCopy(0, 2);
                files.SetMessageSpeed(0, 1);
                Reject(staleSource.Confirm);
                Check(files.Read(2) is null, "changed source is not copied");
                var staleTarget = files.PrepareCopy(0, 1);
                files.SetMessageSpeed(1, 0);
                Reject(staleTarget.Confirm);
                Check(files.Read(1) == new StartupFile("Al", 0), "changed target must survive confirmation");
                continue;

                void Tap(FrontendInput input)
                {
                    menu.Tick(input);
                    menu.Tick(FrontendInput.None);
                }

                void OpenCopy()
                {
                    Tap(FrontendInput.Up);
                    Tap(FrontendInput.A);
                    Check(menu.Screen == FileSelectionScreen.CopySource, "enter Copy from the lower menu");
                }

                string[] Snapshot(Game title) => Directory.EnumerateFiles(root.FullName, $"{title.ToString().ToLowerInvariant()}-*.orfs")
                    .Order().Select(path => Convert.ToHexString(File.ReadAllBytes(path))).ToArray();

                void Check(bool success, string detail)
                {
                    if (!success)
                        throw new InvalidDataException($"{game} Copy File: {detail}.");
                }
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void Reject(Action confirm)
    {
        try { confirm(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidDataException("A Copy File operation that must be rejected succeeded.");
    }
}
