namespace Oracles;

// businessScrub.s: $ce:$06 checks the live companion before $5f:$05 runs.
internal sealed class MtCuccoBusinessScrub(NpcCharacter npc, BusinessScrubDatabase data,
    OracleRoomData room, SeasonsGameplaySession session) : BusinessScrubRoomEntity(npc, data),
    INativeInteractionRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int Shield = 6, FourthEssence = 0x08;
    public bool NativeInitializationPending { get; private set; } = true;
    public bool Finished { get; private set; }
    public bool UpdatesDuringRoomEntityFreeze => true;

    private void InitializeMerchant()
    {
        NativeInitializationPending = false;
        if (CompanionRuntimeState.IsActive(session.Memory, SpecialObjectId.Moosh) ||
            (session.Save.ReadField("wEssencesObtained") & FourthEssence) == 0)
        {
            Npc.SetActive(false);
            Finished = true;
            return;
        }
        var entities = session.Entities;
        Initialize(room, entities.AnimationTick(), entities.OnRoomTileChanged, session.Inventory.ShieldLevel);
        ShopRules.SetPriceText(session.Memory, Offer.Price);
        AllocateBushSlot(entities);
    }

    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) InitializeMerchant();
        else if (!Finished) base.UpdateFrame(frame, spawns);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) InitializeMerchant();
        return Npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
