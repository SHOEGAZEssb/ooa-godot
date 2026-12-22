namespace Oracles;

// An admitted object that needs its native graphics before its handler runs.
// The provider selects the header requested by the handler, not by room or raw placement.
internal interface INativeObjectGraphicsInitialization
{
    byte? PendingGraphicsHeader { get; }
    // Existing room-admission bindings do not yet model every in-room
    // creation event. Audited dynamic providers opt into the same loader
    // on every native state-zero visit, without assuming warm residency.
    bool GraphicsOnlyOnRoomArrival => true;
}
