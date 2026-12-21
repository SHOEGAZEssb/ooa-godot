namespace Oracles;

// An admitted object that needs its native graphics before its handler runs.
// The provider selects the header requested by the handler, not by room or raw placement.
internal interface IRoomArrivalObjectGraphics
{
    byte? PendingGraphicsHeader { get; }
}
