
namespace Oracles;

internal interface IRoomBlocker
{
    bool BlocksLink(Vector2 linkCenter);
    // Native post-movement interaction clamps must see the completed
    // fixed-point displacement instead of vetoing its destination.
    bool BlocksBeforeInteractions => true;
}
