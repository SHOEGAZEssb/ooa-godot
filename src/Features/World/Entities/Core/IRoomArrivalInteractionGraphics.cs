namespace Oracles;

// An admitted state-zero interaction that actually calls interactionInitGraphics.
// The provider selects the subid used by that call, not the placement's raw subid.
internal interface IRoomArrivalInteractionGraphics
{
    byte? PendingGraphicsHeader { get; }
}
