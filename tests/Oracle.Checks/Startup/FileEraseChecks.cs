using Oracle.Core;

internal static class FileEraseChecks
{
    internal static void Verify()
    {
        var root = Directory.CreateTempSubdirectory("oracle-erase-");
        try
        {
            var oldFormat = Path.Combine(root.FullName, "legacy.sav");
            File.WriteAllBytes(oldFormat, [0x12, 0x34]);
            foreach (var game in Enum.GetValues<Game>())
            {
                var files = new StartupSaveDirectory(root.FullName, game);
                files.Create(0, new("Al", 2));
                files.Create(1, new("Din", 3));
                var menu = new FileSelection(files, supportsErase: false);
                OpenBottom();
                Check(menu.Screen == FileSelectionScreen.Files, "older visual packs keep the menu usable");
                menu = new FileSelection(files);

                OpenErase();
                ChooseFirst();
                Tap(FrontendInput.B);
                Check(menu.Screen == FileSelectionScreen.EraseSelect && menu.Selection == 0 &&
                      files.Read(0) is not null, "cancel backs up without erasing");
                Tap(FrontendInput.A);
                Tap(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.Files && files.Read(0) is not null, "default Quit does not erase");

                OpenErase();
                ChooseFirst();
                Tap(FrontendInput.Right);
                menu.Tick(FrontendInput.A);
                Check(menu.Screen == FileSelectionScreen.EraseDrain && menu.EraseDisplayedQuarters == 12,
                    "explicit Erase starts at the file's full heart capacity");
                for (var tick = 1; tick <= 25; tick++)
                {
                    menu.Tick(tick == 5 ? FrontendInput.B : FrontendInput.None);
                    Check(menu.EraseDisplayedQuarters == 12 - tick / 2 && files.Read(0) is not null,
                        "the original drains one quarter every two updates before writing");
                }
                menu.Tick(FrontendInput.None);
                Check(menu.ErasedSlot == 0 && files.Read(0) is null && menu.FileAt(0) is null,
                    "erase only the confirmed slot after 26 updates");
                menu.Tick(FrontendInput.None);
                Check(menu.Screen == FileSelectionScreen.Files &&
                      files.Read(1) == new StartupFile("Din", 3), "unselected slots survive");

                var stale = files.PrepareErase(1);
                files.SetMessageSpeed(1, 4);
                try
                {
                    stale.Confirm();
                    throw new InvalidDataException("A modified slot was erased.");
                }
                catch (InvalidOperationException)
                {
                    Check(files.Read(1) == new StartupFile("Din", 4), "the revision guard preserved the modified slot");
                }
                files.PrepareErase(2).Confirm();
                Check(files.Read(2) is null, "confirming an empty slot is a no-op");
                Check(File.ReadAllBytes(oldFormat).AsSpan().SequenceEqual(new byte[] { 0x12, 0x34 }),
                    "older-format saves are outside erasure");
                continue;

                void Tap(FrontendInput input)
                {
                    menu.Tick(input);
                    menu.Tick(FrontendInput.None);
                }

                void OpenBottom()
                {
                    Tap(FrontendInput.Up);
                    Tap(FrontendInput.Right);
                    Tap(FrontendInput.A);
                }

                void OpenErase()
                {
                    OpenBottom();
                    Check(menu.Screen == FileSelectionScreen.EraseSelect && menu.Selection == 3,
                        "start on the native Quit row");
                }

                void ChooseFirst()
                {
                    Tap(FrontendInput.Down);
                    Tap(FrontendInput.A);
                    Check(menu.Screen == FileSelectionScreen.EraseConfirm && menu.LowerChoice == 0,
                        "confirmation defaults to Quit");
                }

                void Check(bool success, string detail)
                {
                    if (!success)
                        throw new InvalidDataException($"{game} Erase File: {detail}.");
                }
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
