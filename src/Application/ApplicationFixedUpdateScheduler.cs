
namespace Oracles;

/// <summary>
/// Converts host presentation time into complete original-engine updates.
/// Every consumer is advanced from the callback so subsystems cannot catch up
/// in separate batches.
/// </summary>
internal sealed class ApplicationFixedUpdateScheduler
{
    private readonly FixedUpdateClock _clock = new();

    internal long UpdateCount { get; private set; }
    internal double Remainder => _clock.Remainder;

    internal int Advance(double delta, Action update)
    {
        ArgumentNullException.ThrowIfNull(update);
        int updates = _clock.Consume(delta);
        for (int index = 0; index < updates; index++)
        {
            UpdateCount++;
            update();
        }
        return updates;
    }

    internal void Reset()
    {
        _clock.Reset();
        UpdateCount = 0;
    }
}
