namespace Oracles;

/// <summary>
/// INTERAC_TOKAY $48:$06-$0a plus the related INTERAC_ACCESSORY $63 created
/// by tokayInitHeldItem. The accessory is frozen on its initial frame and
/// follows the Tokay at the source offset bc=$f400 (Y -12, X 0).
/// </summary>
internal partial class TokayHoldingItemCharacter : TokayCharacter
{
    private bool _heldItemVisible;

    internal TokayHeldItemRecord HeldItem { get; private set; }
    internal bool HeldItemVisible => _heldItemVisible && Active;
    internal void InitializeHoldingItem(
        NpcRecord record,
        TokayHeldItemRecord item,
        bool itemReturned)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        HeldItem = item;
        Initialize(record, AgesGameContent.AssetRoot);
        if (record.Id != AgesInteractionId.Tokay || record.SubId != item.SubId ||
            record.SubId is < 0x06 or > 0x0a)
        {
            throw new InvalidOperationException(
                $"NPC {record.Group}:{record.Room:x2} " +
                $"${record.Id:x2}:${record.SubId:x2} cannot hold imported " +
                $"Tokay item ${item.SubId:x2}.");
        }

        AnimationDefinition animation =
            OracleGraphicsCache.GetAnimationDefinition(item.ItemAnimation);
        if (animation.Frames.Length == 0)
        {
            throw new InvalidOperationException(
                $"INTERAC_ACCESSORY $63:${item.ItemGraphic:x2} has no " +
                "imported animation frames.");
        }
        _heldItemVisible = !itemReturned;
        QueueRedraw();
    }

    internal void RemoveHeldItem()
    {
        if (!_heldItemVisible)
            return;
        _heldItemVisible = false;
        QueueRedraw();
    }

}
