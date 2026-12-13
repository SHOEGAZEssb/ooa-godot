namespace Oracles;

internal sealed class SubrosianMarketScriptHost(SubrosianMarketItem item, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, int shelf)
    : SeasonsTalkNpcScriptHost(item, session, data, data.Program(SeasonsInteractionId.SubrosianShop, shelf, 0))
{
    protected override int? TextNumber => item.OreCost;

    public override void RunNativeHandler(string handler)
    {
        const string prefix = "market-purchase ";
        if (!handler.StartsWith(prefix, StringComparison.Ordinal))
        {
            base.RunNativeHandler(handler);
            return;
        }
        int mask = Convert.ToInt32(handler[(prefix.Length + 1)..], 16);
        const string purchases = "wBoughtSubrosianShopItems";
        Session.Save.WriteField(purchases, (byte)(Session.Save.ReadField(purchases) | mask));
    }

    // The slot reads var3d on script return, including scriptend inside buyItem.
    public override void ScriptEnded() { }
}
