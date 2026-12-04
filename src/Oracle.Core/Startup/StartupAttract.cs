namespace Oracle.Core;

/// <summary>Shared cold-boot input gates, independent of Godot and file storage.</summary>
public sealed class StartupAttract(Func<StartupStage, int> length, int titleInputUpdate)
{
    public const double UpdatesPerSecond = 4194304.0 / 70224.0;
    private bool _startPreviouslyHeld;
    public StartupStage Stage { get; private set; }
    public int Frame { get; private set; }
    public bool FileSelectRequested { get; private set; }

    /// <summary>Advance the logo, original movie and title loop by one hardware update.</summary>
    public void Tick(bool startHeld)
    {
        var pressed = startHeld && !_startPreviouslyHeld;
        _startPreviouslyHeld = startHeld;
        if (FileSelectRequested)
            return;

        if (pressed && Stage == StartupStage.Movie)
        {
            Stage = StartupStage.Title;
            Frame = 0;
            return;
        }

        if (pressed && Stage == StartupStage.Title && Frame >= titleInputUpdate && Frame < length(StartupStage.Title) - 32)
        {
            FileSelectRequested = true;
            return;
        }

        if (++Frame == length(Stage))
        {
            Stage = Stage == StartupStage.Title ? StartupStage.Logo : Stage + 1;
            Frame = 0;
        }
    }
}
