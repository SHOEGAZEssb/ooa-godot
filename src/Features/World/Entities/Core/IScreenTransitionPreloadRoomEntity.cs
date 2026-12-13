
namespace Oracles;

/// <summary>
/// During scroll preload, finish native state 0 including contacts, allocation and RNG, then freeze later
/// states. Hidden controllers may defer initialization to their physical slot visit to preserve producer
/// order.
/// </summary>
internal interface IScreenTransitionPreloadRoomEntity
{
    // some handlers need their physical slot visit (e.g. a shared RNG draw).
    // Later slots must wait with them to preserve native producer order.
    bool RequiresFirstScrollUpdate => false;

    ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns);

    ScreenTransitionPresentation PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns) =>
        PrepareForScreenTransition(spawns);
}

/// <summary>
/// The resolved drawing state after an incoming object's source state 0.
/// Hidden is valid only when state 0 intentionally leaves no drawable object.
/// </summary>
internal enum ScreenTransitionPresentation
{
    Visible,
    Hidden
}
