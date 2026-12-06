namespace Oracles;

internal static class NpcStorySelectors
{
    internal static NpcStorySelector ForPack(string pack, string name, GeneratedTableRow row, int column, NpcStoryRule use)
    {
        var selector = name switch
        {
            "global-flag" => NpcStorySelector.GlobalFlag,
            "current-room-flag" => NpcStorySelector.CurrentRoomFlag,
            _ => (OracleAssetPack.GameFor(pack) switch
            {
                OracleGame.Ages => AgesNpcStoryState.Selector(name),
                OracleGame.Seasons => SeasonsNpcStoryState.Selector(name),
                _ => null
            }) ?? throw row.Invalid(column, $"a supported NPC story selector for {pack}")
        };
        return (selector.Rules & use) != 0 ? selector :
            throw row.Invalid(column, $"a {use} story selector for {pack}");
    }
}
