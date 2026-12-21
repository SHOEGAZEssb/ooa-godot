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
            bool capturePixels = !args.Contains("--tas-state-only");
            if (capturePixels && DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("Pixel replay needs a renderer. Use an offscreen display, not --headless.");

            _tasReplay = new(input[inputPrefix.Length..], output[outputPrefix.Length..], capturePixels);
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
            if (capturePixels) RenderingServer.FramePostDraw += CaptureTasFrame;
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
            if (!_tasReplay!.TryReadInput(_applicationInput, out bool advance, out bool capture))
            {
                StopTasReplay();
                GetTree().Quit();
                return;
            }
            if (advance)
            {
                _tasReplay.RecordUpdate(TasState(includeGameplay: true));
                AdvanceApplicationUpdate();
            }
            else AdvanceTasDisplayContinuation();
            AdvanceGameplayPreparation();
            _tasCapturePending = capture && _tasReplay.CapturePixels;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
    }

    internal bool AdvanceTasDisplayContinuation()
    {
        // a captured LCD paint can occur while graphics DMA has suspended an
        // object pass. Resume it without recording a second main update.
        if (_gameplaySession?.ObjectPassSuspended != true) return false;
        AdvanceApplicationUpdate();
        return true;
    }

    private void CaptureTasFrame()
    {
        if (!_tasCapturePending || _tasReplay is null) return;
        try
        {
            using var image = GetViewport().GetTexture().GetImage();
            _tasReplay.WriteImage(image, TasState());
            _tasCapturePending = false;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
    }

    private object TasState(bool includeGameplay = false)
    {
        var active = _gameplaySession is { Active: true };
        return new
        {
            frontend = _frontendIntro?.Stage.ToString(),
            frontend_state = _frontendIntro?.State,
            frontend_counter = _frontendIntro?.Counter,
            white_fade_offset = _frontendIntroScreen?.WhiteFadeOffset,
            displayed_white_fade_offset = _frontendIntroScreen?.DisplayedWhiteFadeOffset,
            file_select = _mainMenu is not null,
            menu_page = _mainMenu?.CurrentPage.ToString(),
            menu_cursor = _mainMenu?.Cursor,
            pregame = _newGameIntro is not null,
            prologue_stage = _newGameIntro?.CurrentStage.ToString(),
            prologue_dialogue_open = _newGameIntroScreen?.Dialogue.IsOpen,
            group = active ? (int?)_rooms.ActiveGroup : null,
            room = active ? (int?)_rooms.CurrentRoom.Id : null,
            link_x = active ? (float?)_scene.Player.Position.X : null,
            link_y = active ? (float?)_scene.Player.Position.Y : null,
            gameplay = active && includeGameplay && _newGameIntro is null ? TasGameplayState(_gameplaySession!) : null
        };
    }

    private object TasGameplayState(GameplaySession session)
    {
        var link = _scene.Player;
        var inventory = session.Inventory;
        var memory = inventory.RuntimeState;
        // The Game Boy stores the low and high bytes of each 8.8 coordinate.
        static int FixedCoordinate(float value) => (int)MathF.Round(value * 256) & 0xffff;
        return new
        {
            group = _rooms.ActiveGroup,
            room = _rooms.CurrentRoom.Id,
            x_fixed = FixedCoordinate(link.PrecisePosition.X),
            y_fixed = FixedCoordinate(link.PrecisePosition.Y),
            facing = memory.ReadWramByte(0xd008),
            link_anim_mode = memory.ReadWramByte(0xd030),
            link_anim_graphic = memory.ReadWramByte(0xd031),
            link_anim_counter = memory.ReadWramByte(0xd020),
            health_quarters = inventory.HealthQuarters,
            max_health_quarters = inventory.MaxHealthQuarters,
            rupees = inventory.Rupees,
            equipped_a = inventory.EquippedA,
            equipped_b = inventory.EquippedB,
            sword_level = inventory.SwordLevel,
            dialogue_open = _scene.Dialogue.IsOpen
        };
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
        if (_tasReplay.CapturePixels) RenderingServer.FramePostDraw -= CaptureTasFrame;
        _tasReplay.Dispose();
        _tasReplay = null;
    }
}
