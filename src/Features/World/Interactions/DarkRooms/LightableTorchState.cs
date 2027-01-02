
namespace Oracles;

/// <summary>
/// Room-local wNumTorchesLit state shared by torch creators and consumers.
/// The original counter is common to dark-room handlers and the generic
/// INTERAC_CREATE_OBJECT_AT_EACH_TILEINDEX torch pointer.
/// </summary>
internal class LightableTorchState
{
    internal int LitCount { get; private set; }
    internal int TotalTorches { get; private set; }
    internal void DecrementLitCount() => LitCount = (LitCount - 1) & 0xff;

    internal void InitializeNativeCounts(int total, int lit)
    {
        if (total is < 0 or > 255 || lit < 0 || lit > total)
            throw new ArgumentOutOfRangeException(nameof(total));
        TotalTorches = total;
        LitCount = lit;
    }

    internal void SetTotalTorches(int count)
    {
        if (count < 0)
        {
            throw new InvalidOperationException(
                "The room-local torch total cannot be negative.");
        }
        TotalTorches = count;
    }

    internal void IncrementLitCount()
    {
        // partCode06 increments a shared byte. Recreating permanent torches
        // (miscPuzzles_subid07) does not reset it or impose a room-total bound.
        LitCount = (LitCount + 1) & 0xff;
    }
}
