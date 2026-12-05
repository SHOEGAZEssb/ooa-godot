namespace Oracle.Core;

/// <summary>Shared cold-boot input gates, independent of Godot and file storage.</summary>
public sealed class StartupAttract(Func<StartupStage, int> length, int titleInputUpdate, int? repeatLogoLength = null)
{
    public const double UpdatesPerSecond = 4194304.0 / 70224.0;
    public const int FileMenuHandoffUpdates = 37;
    public const int TitleAutoFadeUpdates = 32;
    private const int MovieLoadUpdates = 16;

    public static (int White, int MasterLevel) FileMenuFadeAt(int update)
    {
        if (update is < 0 or >= FileMenuHandoffUpdates)
            throw new ArgumentOutOfRangeException(nameof(update));
        return (Math.Min(31, update), 7 - Math.Max(0, (update + 2) / 8));
    }

    private bool _startPreviouslyHeld;
    public StartupStage Stage { get; private set; }
    public int Frame { get; private set; }
    public bool FileSelectRequested { get; private set; }

    /// <summary>The cartridge has returned from its title timer, not powered on again.</summary>
    public bool IsRepeating { get; private set; }

    /// <summary>Advance the logo, original movie and title loop by one hardware update.</summary>
    public void Tick(bool startHeld)
    {
        // The movie accepts Start on its first update. The following LCD-off
        // graphics load suspends the joypad poll, so a held press can still
        // become a new edge when polling resumes.
        var polling = Stage != StartupStage.Movie || Frame == 0 || Frame > MovieLoadUpdates;
        var pressed = polling && startHeld && !_startPreviouslyHeld;
        if (polling)
            _startPreviouslyHeld = startHeld;
        if (FileSelectRequested)
            return;

        if (pressed && Stage == StartupStage.Movie)
        {
            Stage = StartupStage.Title;
            Frame = 0;
            return;
        }

        if (pressed && Stage == StartupStage.Title && Frame >= titleInputUpdate && Frame < length(StartupStage.Title) - TitleAutoFadeUpdates)
        {
            FileSelectRequested = true;
            return;
        }

        var duration = Stage == StartupStage.Logo && IsRepeating ? repeatLogoLength ?? length(Stage) : length(Stage);
        if (++Frame == duration)
        {
            if (Stage == StartupStage.Title)
            {
                Stage = StartupStage.Logo;
                IsRepeating = true;
            }
            else
                Stage++;
            Frame = 0;
        }
    }
}
