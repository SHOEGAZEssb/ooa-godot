using Oracle.Core;

internal static class SaveMenuChecks
{
    internal static void Verify(string directory)
    {
        string[] native =
        [
            "071701eaef434277bede72993eb3b8419ec17cd7d37a9d9b2ae07637cb01567b",
            "28b8bc016380b329f48d07e8d679485ea3f1257a17dbebabfce86cf369a68f82",
            "a631cca13bb0ad1014edce7760535f5496e845a273710d15ec84c249b0dc760a",
            "e3233df5326f861a52b808be187f8b1ec871ef463a27d93067f37e1d80e0d99c",
        ];
        foreach (var game in new[] { "ages", "seasons" })
        {
            using var source = File.OpenRead(Path.Combine(directory, $"{game}-save-menu.orsm"));
            var artwork = SaveMenuArt.Read(source);
            for (var index = 0; index < native.Length; index++)
            {
                SaveMenuChoice? cursor = index == 0 ? null : (SaveMenuChoice)(index - 1);
                var hash = System.Security.Cryptography.SHA256.HashData(artwork.SourceFrame(cursor));
                Check(Convert.ToHexStringLower(hash) == native[index]);
            }
        }

        foreach (var choice in Enum.GetValues<SaveMenuChoice>())
        {
            var menu = new SaveMenu();
            for (var age = 0; age < 28; age++)
            {
                menu.Tick(FrontendInput.Start | FrontendInput.Select);
                Check(menu.Phase == SaveMenuPhase.Opening && menu.PendingSave is null);
            }
            menu.Tick(FrontendInput.Start | FrontendInput.Select);
            Check(menu.Phase == SaveMenuPhase.Selecting && menu.Cursor == SaveMenuChoice.Continue);
            menu.Tick(FrontendInput.Up);
            Check(menu.Cursor == SaveMenuChoice.Continue);
            for (var row = 0; row < (int)choice; row++)
            {
                menu.Tick(FrontendInput.Down);
                menu.Tick(FrontendInput.Down);
                Check((int)menu.Cursor == row + 1);
                menu.Tick(FrontendInput.None);
            }
            menu.Tick(FrontendInput.A);
            Check(menu.Phase == SaveMenuPhase.Confirmed &&
                  menu.PendingSave == (choice == SaveMenuChoice.Continue ? null : choice));
            for (var age = 0; age < 29; age++)
            {
                menu.Tick(FrontendInput.A);
                Check(menu.Outcome is null && menu.PendingSave is null);
            }
            menu.Tick(FrontendInput.None);
            Check(menu.Phase == SaveMenuPhase.Closed && menu.Outcome == choice);
        }

        var cancel = new SaveMenu();
        for (var i = 0; i < 29; i++)
            cancel.Tick(FrontendInput.None);
        cancel.Tick(FrontendInput.Down);
        cancel.Tick(FrontendInput.None);
        cancel.Tick(FrontendInput.Down);
        cancel.Tick(FrontendInput.None);
        cancel.Tick(FrontendInput.Down);
        Check(cancel.Cursor == SaveMenuChoice.SaveAndQuit);
        cancel.Tick(FrontendInput.B);
        Check(cancel.Phase == SaveMenuPhase.Closed && cancel.PendingSave is null &&
              cancel.Outcome == SaveMenuChoice.Continue);

        static void Check(bool success)
        {
            if (!success)
                throw new InvalidDataException("Save dialogue input did not match the two original games.");
        }
    }
}
