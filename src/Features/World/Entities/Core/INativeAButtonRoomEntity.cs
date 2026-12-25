namespace Oracles;

// Non-NPC interactions registered in the same native A-button list.
internal interface INativeAButtonRoomEntity
{
    bool TryQueueAButton(Player player);
}
