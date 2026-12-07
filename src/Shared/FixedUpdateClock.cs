
namespace Oracles;

internal sealed class FixedUpdateClock
{
    internal const int UpdatesPerSecond = 60;
    internal const double UpdateDelta = 1.0 / UpdatesPerSecond;

    internal double Remainder { get; private set; }

    internal int Consume(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        Remainder += delta * UpdatesPerSecond;
        int updates = (int)Math.Floor(Remainder + 1e-9);
        Remainder -= updates;
        return updates;
    }

    internal void Reset() => Remainder = 0.0;
}
