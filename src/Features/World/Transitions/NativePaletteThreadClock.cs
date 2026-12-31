namespace Oracles;

// bank1.paletteFadeHandler01-04/08 and delayed variants09-0c.
// The owning foreground phase advances the same native clock regardless of
// whether it publishes palette data, a room effect, or a full-screen overlay.
internal sealed class NativePaletteThreadClock
{
    private int _direction, _delay, _counter, _speed, _mode;
    private bool _black;

    internal int Offset { get; private set; }
    internal int Mode => _mode;
    internal bool Active => _mode != 0;

    // Magnitude of the negative offset for modes03/04; unsigned offset
    // for white and palette-mix modes.
    internal void BeginFade(bool black, bool outward, int delay = 1, int speed = 1)
    {
        if (delay < 1) throw new ArgumentOutOfRangeException(nameof(delay));
        if (speed < 1) throw new ArgumentOutOfRangeException(nameof(speed));
        _black = black;
        _direction = outward ? 1 : -1;
        _delay = delay;
        _speed = speed;
        _counter = 1; // setPaletteThreadDelay starts at one, then refills.
        _mode = (black ? (outward ? 3 : 4) : (outward ? 1 : 2)) | (delay > 1 ? 8 : 0);
        Offset = outward ? 0 : 32;
    }

    internal void BeginMix()
    {
        _mode = 8; // startFadeBetweenTwoPalettes
        Offset = 32;
    }

    internal void Cancel() => _mode = 0;

    // The terminal call clears the mode without uploading a palette.
    // The caller can still finish its presentation on that same visit.
    internal NativePaletteClockStep Advance()
    {
        if (!Active) return NativePaletteClockStep.Waiting;
        if (_mode == 8)
        {
            if (--Offset != 0) return NativePaletteClockStep.Published;
        }
        else
        {
            if (--_counter != 0) return NativePaletteClockStep.Waiting;
            _counter = _delay;
            Offset += _direction * _speed;
            bool finished = _black
                ? Offset > 32 || Offset <= 0
                : Offset >= 32 || Offset < 0;
            if (!finished) return NativePaletteClockStep.Published;
        }
        Cancel();
        return NativePaletteClockStep.Completed;
    }
}

internal enum NativePaletteClockStep
{
    Waiting,
    Published,
    Completed
}
