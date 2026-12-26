namespace Oracles;

// The room retains only the selected stock lane for cancellation and diagnostics.
// Each $81 interaction owns its own imported script and native slot.
internal sealed class TokayTradingEvent(
    RoomEventContext context, TokayInteractionDatabase interactions, TokayShopDatabase shop) : IRoomEvent
{
    private TokayShopItemScriptHost? _selected;
    internal RoomEventContext Context => context;
    internal TokayShopDatabase Shop => shop;
    internal TokayInteractionDatabase Interactions => interactions;
    internal TokayTradingStage Stage => _selected?.Stage ?? TokayTradingStage.Inactive;
    public bool HasState => Stage != TokayTradingStage.Inactive;
    public bool BlocksGameplay => false; // NativeScriptInputControl owns the original masks.
    public bool RequiresRoomEventUpdate => false;

    internal void Select(TokayShopItemScriptHost host) => _selected = host;

    // Direct fixture selection uses the same slot queue as gameplay.
    internal bool TryInteractPlayer(Player player) =>
        context.Entities.EntityAdapters<TokayShopItemRoomEntity>()
            .OrderBy(item => context.Entities.InteractionSlot(item.Node))
            .Any(item => item.TryQueueAButton(player));

    public void UpdateFrame() { }

    public void Cancel()
    {
        _selected?.Cancel();
        _selected = null;
    }

    internal static int ShopRewardObjectParameter(int treasure, int subId) => (treasure, subId) switch
    {
        (TreasureId.Feather, 0x02) => 0x01,
        (TreasureId.Bracelet, 0x03) => 0x01,
        (TreasureId.Shovel, 0x02) => 0x00,
        (TreasureId.Shield, >= 0x00 and <= 0x02) => subId + 1,
        _ => throw new InvalidOperationException(
            $"tokayShopItemScript has no reward contract for ${treasure:x2}:${subId:x2}.")
    };
}

internal enum TokayTradingStage
{
    Inactive,
    Pending,
    ShopPrompt,
    ShopResultText,
    ShopReturnText,
    ShopReward
}
