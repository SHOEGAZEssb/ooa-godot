
namespace Oracles;

// object_code/ages/interactions/miscMan2.s:getGameProgress_1/_2 and zora.s.
internal static class AgesNpcStoryState
{
    private static readonly NpcStorySelector Progress1 = new("game-progress-1", 5,
        (_, save, _, _) => GetGameProgress1(save), NpcStoryRule.Dialogue | NpcStoryRule.Visibility);
    private static readonly NpcStorySelector Progress2 = new("game-progress-2", 7,
        (_, save, _, _) => GetGameProgress2(save), NpcStoryRule.Dialogue | NpcStoryRule.Position | NpcStoryRule.Visibility);
    private static readonly NpcStorySelector ZoraWorld = new("zora-world", 2,
        (_, save, _, _) => !save.HasGlobalFlag(AgesGlobalFlag.KingZoraCured) ? 0 :
            save.HasGlobalFlag(AgesGlobalFlag.WaterPollutionFixed) ? 2 : 1);
    private static readonly NpcStorySelector WaterPollution = new("water-pollution", 1,
        (_, save, _, _) => save.HasGlobalFlag(AgesGlobalFlag.WaterPollutionFixed) ? 1 : 0);

    internal static NpcStorySelector? Selector(string name) => name switch
    {
        "game-progress-1" => Progress1, "game-progress-2" => Progress2,
        "zora-world" => ZoraWorld, "water-pollution" => WaterPollution, _ => null
    };

    internal static int GetGameProgress1(OracleSaveData save)
    {
        if (save.Game != OracleGame.Ages) throw new NotSupportedException("getGameProgress_1 is an Ages NPC selector.");
        if (save.HasGlobalFlag(AgesGlobalFlag.FinishedGame)) return 5;
        if (save.HasGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame)) return 4;
        byte essences = save.ReadField("wEssencesObtained");
        if (essences == 0) return 0;
        int highest = HighestSetBit(essences);
        if (highest >= 6) return 3;
        if (save.HasGlobalFlag(AgesGlobalFlag.SavedNayru)) return 2;
        return highest >= 2 ? 1 : 0;
    }

    internal static int GetGameProgress2(OracleSaveData save)
    {
        if (save.Game != OracleGame.Ages) throw new NotSupportedException("getGameProgress_2 is an Ages NPC selector.");
        if (save.HasGlobalFlag(AgesGlobalFlag.FinishedGame)) return 7;
        if (save.IsLinkedGame && save.HasRoomFlag(4, 0xfc, OracleSaveData.RoomFlag80)) return 6;
        if (save.HasGlobalFlag(AgesGlobalFlag.SawTwinrovaBeforeEndgame)) return 5;
        byte essences = save.ReadField("wEssencesObtained");
        if (essences == 0) return 0;
        int highest = HighestSetBit(essences);
        if (highest >= 6) return 4;
        if (save.HasGlobalFlag(AgesGlobalFlag.SavedNayru)) return 3;
        return highest >= 3 ? 2 : highest >= 1 ? 1 : 0;
    }

    private static int HighestSetBit(byte value)
    {
        int bit = 7;
        while ((value & (1 << bit)) == 0) bit--;
        return bit;
    }
}
