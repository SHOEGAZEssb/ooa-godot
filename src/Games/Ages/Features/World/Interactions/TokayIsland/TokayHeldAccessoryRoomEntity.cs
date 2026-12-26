namespace Oracles;

// The ordinary holder supplies its imported item variant to the shared handler.
internal sealed partial class TokayHeldAccessoryRoomEntity(TokayHoldingItemCharacter parent, RoomEntityManager owner)
    : NativeStaticAccessoryRoomEntity(owner, parent, parent.HeldItem.ItemGraphic,
        parent.HeldItem.ItemSprite, parent.HeldItem.ItemTileBase, parent.HeldItem.ItemPalette,
        parent.HeldItem.ItemAnimation, () => parent.HeldItemVisible, "TokayHeldAccessory");
