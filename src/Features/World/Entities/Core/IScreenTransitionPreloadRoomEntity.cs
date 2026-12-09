
namespace Oracles;

/// <summary>
/// Declares source state-0 work that must finish while a destination room is
/// preloaded for scrolling. The original enemy and interaction dispatchers
/// continue updating state 0 while scrolling, then freeze later states.
/// Implementations must preserve any state-0 graphics, visibility/deletion,
/// child creation, counter, and RNG effects without advancing state-8+
/// movement, animation, or scripts. Contact work explicitly executed by state
/// zero still runs and can require the live Player overload.
/// Invisible native controllers can resolve Hidden without running state zero
/// ahead of its physical slot visit, retaining same-pass producer/consumer order.
/// </summary>
internal interface IScreenTransitionPreloadRoomEntity
{
    // Some handlers need their physical slot visit (e.g. a shared RNG draw).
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
