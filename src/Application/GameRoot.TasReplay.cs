namespace Oracles;

public partial class GameRoot
{
    private TasReplayCapture? _tasReplay;
    private bool _tasCapturePending;

    private bool TryStartTasReplay()
    {
        const string inputPrefix = "--tas-input=";
        const string outputPrefix = "--tas-output=";
        var args = OS.GetCmdlineUserArgs();
        var input = Array.Find(args, arg => arg.StartsWith(inputPrefix, StringComparison.Ordinal));
        if (input is null) return false;

        try
        {
            var output = Array.Find(args, arg => arg.StartsWith(outputPrefix, StringComparison.Ordinal));
            if (output is null || output.Length == outputPrefix.Length || input.Length == inputPrefix.Length)
                throw new ArgumentException("Supply both --tas-input=FILE and --tas-output=DIRECTORY.");
            if (DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("Pixel replay needs a renderer. Use an offscreen display, not --headless.");

            _tasReplay = new(input[inputPrefix.Length..], output[outputPrefix.Length..]);
            _persistSaveData = false;
            _selectedGame = _launchOptions.DirectGame;
            // Pin the movie's game without inheriting direct room/debug launch
            // semantics when the recorded inputs create and open a file.
            _launchOptions = new LaunchOptions([]);
            _sound.SelectContent(new OracleSoundData(AssetRoot));
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            // The console's hardware bootstrap is outside the port. Both traces
            // begin with the first update of the game's Capcom intro.
            StartFrontend(startAtTitle: false);
            RenderingServer.FramePostDraw += CaptureTasFrame;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
        return true;
    }

    private void AdvanceTasReplay()
    {
        if (_tasCapturePending) return;

        try
        {
            // Host-only scene construction must never consume a movie row.
            if (_loadingSavedGame)
            {
                AdvanceGameplayPreparation();
                return;
            }
            if (!_tasReplay!.TryReadInput(_applicationInput, out bool advance))
            {
                StopTasReplay();
                GetTree().Quit();
                return;
            }
            if (advance) AdvanceApplicationUpdate();
            AdvanceGameplayPreparation();
            _tasCapturePending = true;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
    }

    private void CaptureTasFrame()
    {
        if (!_tasCapturePending || _tasReplay is null) return;
        try
        {
            using var image = GetViewport().GetTexture().GetImage();
            var active = _gameplaySession is { Active: true };
            _tasReplay.WriteImage(image, new
            {
                frontend = _frontendIntro?.Stage.ToString(),
                file_select = _mainMenu is not null,
                pregame = _newGameIntro is not null,
                group = active ? (int?)_rooms.ActiveGroup : null,
                room = active ? (int?)_rooms.CurrentRoom.Id : null,
                link_x = active ? (int?)_runtimeState.ReadWramByte(0xd00d) : null,
                link_y = active ? (int?)_runtimeState.ReadWramByte(0xd00b) : null
            });
            _tasCapturePending = false;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
    }

    private void FailTasReplay(Exception exception)
    {
        GD.PushError($"TAS replay: {exception}");
        StopTasReplay();
        GetTree().Quit(1);
    }

    private void StopTasReplay()
    {
        if (_tasReplay is null) return;
        RenderingServer.FramePostDraw -= CaptureTasFrame;
        _tasReplay.Dispose();
        _tasReplay = null;
    }
}
