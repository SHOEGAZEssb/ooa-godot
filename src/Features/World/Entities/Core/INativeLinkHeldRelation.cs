namespace Oracles;

// The live owner of Link's native relatedObj2, not a stale RAM address.
internal interface INativeLinkHeldRelation
{
    bool IsHeldBy(Player player);
}
