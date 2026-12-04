using Oracle.Core;

internal static class GameSelectorChecks
{
    internal static void Verify()
    {
        var keyboard = new GameSelector();
        Check(keyboard.Selected == Game.Ages && keyboard.Scroll(Game.Ages) == 20 && keyboard.Scroll(Game.Seasons) == 20);
        for (var update = 0; update < 160; update++)
            keyboard.Tick(FrontendInput.None);
        Check(keyboard.Scroll(Game.Ages) == 40 && keyboard.Scroll(Game.Seasons) == 20);
        keyboard.Tick(FrontendInput.Down | FrontendInput.Right);
        Check(keyboard.Selected == Game.Seasons && keyboard.OptionsSelected);
        keyboard.Tick(FrontendInput.A);
        Check(keyboard.OptionsOpened && keyboard.PlayRequested is null);
        keyboard.Tick(FrontendInput.Up);
        Check(keyboard.Selected == Game.Seasons && keyboard.Scroll(Game.Ages) == 40);
        keyboard.CloseOptions(FrontendInput.None);
        keyboard.Tick(FrontendInput.Left | FrontendInput.Up);
        Check(keyboard.Selected == Game.Ages && !keyboard.OptionsSelected);
        keyboard.Tick(FrontendInput.Start);
        Check(keyboard.PlayRequested == Game.Ages);

        var pointer = new GameSelector();
        pointer.Point(Game.Seasons, options: true, confirm: false);
        Check(pointer.Selected == Game.Seasons && pointer.OptionsSelected && !pointer.OptionsOpened);
        pointer.Point(Game.Seasons, options: false, confirm: true);
        Check(pointer.PlayRequested == Game.Seasons);

        static void Check(bool success)
        {
            if (!success)
                throw new InvalidDataException("The launcher diverged from the selector behavior on main.");
        }
    }
}
