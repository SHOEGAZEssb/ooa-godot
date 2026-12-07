
namespace Oracles;

/// <summary>
/// Native INTERAC_BUSINESS_SCRUB $ce sale and result dialogue.
/// </summary>
internal sealed class BusinessScrubEvent(RoomEntityManager entities, InventoryState inventory,
    Action<int> playSound, Func<bool> dialogueOpen, Func<int> takeChoice,
    Action<int, string, bool> showText) : IRoomEvent
{
    private BusinessScrubEventStage _stage;
    private BusinessScrubOffer _offer;
    private BusinessScrubRoomEntity? _native;

    public bool HasState => _stage != BusinessScrubEventStage.Inactive;
    public bool BlocksGameplay => HasState;
    internal BusinessScrubEventStage Stage => _stage;

    public bool TryInteractNpc(NpcCharacter npc)
    {
        if (_stage != BusinessScrubEventStage.Inactive ||
            npc.Record.Id != InteractionId.BusinessScrub)
        {
            return false;
        }

        _native = entities.EntityAdapters<BusinessScrubRoomEntity>()
            .SingleOrDefault(scrub => ReferenceEquals(scrub.Npc, npc));
        if (_native is null) return false;
        npc.SetScriptButtonSensitive(false);
        npc.SetScriptAnimation(_native.Data.Animation(2));
        _native.Talking = true;
        _offer = _native.Offer;
        BusinessScrubOffer offer = _offer;
        showText(offer.PromptText, _native.Data.Text(offer.PromptText).Replace(
            "\\num1", offer.Price.ToString(), StringComparison.Ordinal), true);
        _stage = BusinessScrubEventStage.PurchasePrompt;
        return true;
    }

    public void UpdateFrame()
    {
        if (dialogueOpen())
            return;

        switch (_stage)
        {
            case BusinessScrubEventStage.PurchasePrompt:
                ResolvePurchase(takeChoice());
                break;
            case BusinessScrubEventStage.ResultText:
                FinishTalk();
                break;
        }
    }

    public void Cancel() => FinishTalk();

    private void ResolvePurchase(int choice)
    {
        if ((choice & 0x80) != 0) { FinishTalk(); return; }
        if (choice != 0)
        {
            ShowResult(0x4506);
            return;
        }

        BusinessScrubOffer offer = _offer;
        if (inventory.Rupees < offer.Price)
        {
            ShowResult(0x4507);
            return;
        }
        if (offer.Treasure == TreasureId.Bombs ? inventory.Bombs == inventory.MaxBombs : inventory.HasTreasure(offer.Treasure))
        {
            ShowResult(0x4508);
            return;
        }

        inventory.GiveTreasure(offer.Treasure, offer.Parameter);
        inventory.AddRupees(-offer.Price);
        playSound(SoundId.SndGetSeed);
        ShowResult(0x4505);
    }

    private void ShowResult(int textId)
    {
        showText(textId, _native!.Data.Text(textId), false);
        _stage = BusinessScrubEventStage.ResultText;
    }

    private void FinishTalk()
    {
        if (_native is not null)
        {
            _native.Talking = false;
            _native.Npc.SetScriptAnimation(_native.Data.Animation(4));
            _native.Npc.SetScriptButtonSensitive(true);
        }
        _native = null;
        _stage = BusinessScrubEventStage.Inactive;
    }
}

internal enum BusinessScrubEventStage
{
    Inactive,
    PurchasePrompt,
    ResultText
}
