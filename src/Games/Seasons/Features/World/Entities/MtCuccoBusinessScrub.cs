namespace Oracles;

// businessScrub.s: $ce:$06 checks the live companion before $5f:$05 runs.
internal sealed class MtCuccoBusinessScrub(NpcCharacter npc, BusinessScrubDatabase data,
    OracleRoomData room, SeasonsGameplaySession session) : BusinessScrubRoomEntity(npc, data, room,
        session.Entities, () => session.Inventory.ShieldLevel)
{
    internal const int Shield = 6, FourthEssence = 0x08;
    protected override bool CanInitialize =>
        !CompanionRuntimeState.IsActive(session.Memory, SpecialObjectId.Moosh) &&
        (session.Save.ReadField("wEssencesObtained") & FourthEssence) != 0;

    protected override void OnMerchantInitialized() => ShopRules.SetPriceText(session.Memory, Offer.Price);
}
