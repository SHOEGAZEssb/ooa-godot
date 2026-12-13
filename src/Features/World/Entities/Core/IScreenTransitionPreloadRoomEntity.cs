
namespace Oracles;

/// <summary>
/// Resolve incoming state 0, including contacts, allocation and RNG, then freeze later states.
/// Physical ENEMY slots run on the first scrolling object pass in slot order.
/// </summary>
internal interface IScreenTransitionPreloadRoomEntity
{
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
