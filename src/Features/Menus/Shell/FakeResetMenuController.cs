namespace Oracles;

// bank2.s:runFakeReset ($09) keeps the room and the calling interaction suspended.
internal sealed class FakeResetMenuController(Node layer, string assetRoot, OracleMenuLifecycle lifecycle,
    OracleSoundEngine sound) : IOracleMenuLifecycleClient
{
    private const int HoldUpdates = 120, NormalFadeUpdates = 32;
    private Sprite2D? _logo;
    private int _remaining;

    public string MenuName => "MENU_FAKE_RESET";
    public int OpeningFadeInUpdates => NormalFadeUpdates;
    public int ClosingFadeUpdates => NormalFadeUpdates;
    internal bool IsActive => lifecycle.IsOwnedBy(this);
    internal bool Open() => lifecycle.TryBeginOpening(this);

    internal void Update(double delta)
    {
        if (!lifecycle.IsOpenFor(this))
        {
            lifecycle.Update(this, delta);
            return;
        }
        if (--_remaining != 0) return;
        sound.PlaySound(SoundId.SndCtrlEnable);
        lifecycle.BeginClosing(this);
    }

    public void OpenAtWhite()
    {
        sound.PlaySound(SoundId.SndOpenMenu);
        sound.SetMusicVolume(2);
        sound.PlaySound(SoundId.SndCtrlDisable);
        _remaining = HoldUpdates;
        _logo = new Sprite2D
        {
            Name = "FakeReset", Centered = false, ZIndex = ScreenDrawPriority.DialogueBackdropZIndex,
            Texture = FrontendIntroScreen.BuildCapcom(assetRoot, opaqueBorder: true)
        };
        layer.AddChild(_logo);
    }

    public void CloseAtWhite()
    {
        if (_logo is null) return;
        if (_remaining > 0) sound.PlaySound(SoundId.SndCtrlEnable);
        layer.RemoveChild(_logo);
        _logo.Texture.Dispose();
        _logo.QueueFree();
        _logo = null;
    }

    public void LifecycleClosed() => sound.SetMusicVolume(3);

    internal void Cancel()
    {
        if (IsActive) lifecycle.CloseImmediately(this);
    }
}
