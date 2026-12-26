namespace Oracles;

// Owns a native palette thread independently of a script interpreter's
// installation (which clears Interaction.counter1 and counter2).
internal sealed class NativePaletteTransitionOwner(RoomTransitionController transitions)
{
    private bool _owned;

    internal void WhiteFade(bool fadeOut, int delay = 1, bool advanceDuringGraphicsTransfer = false)
    {
        transitions.BeginNativeWhiteFade(fadeOut, delay, advanceDuringGraphicsTransfer: advanceDuringGraphicsTransfer);
        _owned = true;
    }

    internal void MaskedFade(Color color, bool fadeOut, int backgroundMask, int spriteMask,
        Color[,] background, IReadOnlyDictionary<int, Color[]> sprites, int delay = 1)
    {
        transitions.BeginNativeMaskedFade(color, fadeOut, backgroundMask, spriteMask, background, sprites, delay);
        _owned = true;
    }

    internal void Relinquish() => _owned = false;

    internal void Darken(int offset)
    {
        transitions.BeginNativeRoomDarkening(offset);
        _owned = true;
    }

    internal void Brighten()
    {
        transitions.BeginNativeRoomBrightening();
        _owned = true;
    }

    internal void Advance()
    {
        if (!_owned) return;
        if (!transitions.NativePaletteFadeActive) { _owned = false; return; }
        transitions.AdvanceNativeWhiteFade();
    }

    internal void Cancel()
    {
        if (_owned) transitions.CancelNativeWhiteFade(clearPresentation: true);
        _owned = false;
    }
}
