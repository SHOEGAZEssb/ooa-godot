namespace Oracle.Core;

/// <summary>State of the two-game launcher, including the independent scrolling previews.</summary>
public sealed class GameSelector
{
    private readonly int[] _previewUpdates = [0, 0];
    private FrontendInput _previous;
    public Game Selected { get; private set; } = Game.Ages;
    public bool OptionsSelected { get; private set; }
    public bool OptionsOpened { get; private set; }
    public Game? PlayRequested { get; private set; }

    public int Scroll(Game game)
    {
        var phase = (_previewUpdates[game == Game.Ages ? 0 : 1] / 8 + 20) % 80;
        return phase <= 40 ? phase : 80 - phase;
    }

    public void Tick(FrontendInput buttons)
    {
        var pressed = buttons & ~_previous;
        _previous = buttons;
        if (PlayRequested is not null || OptionsOpened)
            return;
        var up = (pressed & FrontendInput.Up) != 0;
        var down = (pressed & FrontendInput.Down) != 0;
        if (up != down)
            Select(up ? Game.Ages : Game.Seasons, OptionsSelected);
        var left = (pressed & FrontendInput.Left) != 0;
        var right = (pressed & FrontendInput.Right) != 0;
        var cancel = (pressed & FrontendInput.B) != 0;
        var leavingOptions = OptionsSelected && (left || cancel);
        if (left != right)
            OptionsSelected = right;
        if (cancel)
            OptionsSelected = false;
        var frame = Selected == Game.Ages ? 0 : 1;
        _previewUpdates[frame] = (_previewUpdates[frame] + 1) % (80 * 8);
        if (!leavingOptions && (pressed & (FrontendInput.Start | FrontendInput.A)) != 0)
            Confirm();
    }

    public void Point(Game game, bool options, bool confirm)
    {
        if (PlayRequested is not null || OptionsOpened)
            return;
        Select(game, options);
        if (confirm)
            Confirm();
    }

    public void CloseOptions(FrontendInput held)
    {
        OptionsOpened = false;
        _previous = held;
    }

    private void Select(Game game, bool options) => (Selected, OptionsSelected) = (game, options);

    private void Confirm()
    {
        if (OptionsSelected)
            OptionsOpened = true;
        else
            PlayRequested = Selected;
    }
}
