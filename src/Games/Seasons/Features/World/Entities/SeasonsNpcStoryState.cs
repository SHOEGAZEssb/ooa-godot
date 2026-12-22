using System.Numerics;
using static Oracles.SeasonsGlobalFlag;

namespace Oracles;

internal static class SeasonsNpcStoryState
{
    // scriptHelper.s: makuTree_add1bToLowTextIfLinked and seasonsFunc_15_5735.
    internal static int MakuTextLow(OracleRuntimeState memory, int index)
    {
        const int linkedOffset = 0x1b;
        return memory.ReadField("wIsLinkedGame") == 0 ? index : unchecked((byte)(index + linkedOffset));
    }

    internal static int MakuStage(OracleSaveData save)
    {
        if (save.HasGlobalFlag(0x28)) return 14;
        int mask = save.HasTreasure(TreasureId.Essence) ? save.ReadField("wEssencesObtained") : 0;
        if (mask == 0x17) { save.SetGlobalFlag(0x27); return 10; }
        if (mask == 0x1f) return save.HasGlobalFlag(0x27) ? 11 : 5;
        int stage = mask == 0 ? 0 : BitOperations.Log2((uint)mask) + 1;
        if (stage == 1 && save.HasRoomFlag(1, 0x2a, 0x40)) return 9;
        if (stage != 8) return stage;
        return save.ReadField("wc6e5") == 9 ? 13 : save.HasGlobalFlag(GotMakuSeed) ? 12 : 8;
    }

    private static readonly NpcStorySelector Horon = new("seasons-horon", 10,
        (_, save, memory, _) => HoronStage(save, memory ?? throw new InvalidOperationException("Horon stage requires live memory.")), NpcStoryRule.Visibility);
    private static readonly NpcStorySelector Sunken = new("seasons-sunken", 4, (_, save, _, _) => SunkenStage(save), NpcStoryRule.Visibility);
    // goron.s ANDs the healed byte in hFF8D with wIsLinkedGame before initializing $3b:$07.
    private static readonly NpcStorySelector GoronSecret = new("seasons-goron-secret", 1,
        (_, save, memory, _) => BiggoronHealed(save) & (memory ?? throw new InvalidOperationException(
            "Goron secret requires live memory.")).ReadField("wIsLinkedGame"), NpcStoryRule.Visibility);
    internal static NpcStorySelector? Selector(string name) => name switch
    {
        "seasons-horon" => Horon, "seasons-sunken" => Sunken, "seasons-goron-secret" => GoronSecret, _ => null
    };

    internal static int BiggoronHealed(OracleSaveData save)
    {
        const int goronVase = 5;
        return save.HasTreasure(TreasureId.TradeItem) && save.ReadField("wTradeItem") >= goronVase ? 1 : 0;
    }

    // miscNpcs.s:checkNPCStage, including linked-game precedence and noncontiguous essences.
    internal static int HoronStage(OracleSaveData save,OracleRuntimeState memory)
    {
        if (save.HasGlobalFlag(FinishedGame)) return 10;
        int essences = save.ReadField("wEssencesObtained");
        if (!save.HasTreasure(TreasureId.Essence)) return save.HasGlobalFlag(GnarledKeyGiven) ? 1 : 0;
        int highest = BitOperations.Log2((uint)essences), count = BitOperations.PopCount((uint)essences);
        if (memory.ReadField("wIsLinkedGame")!=0)
        {
            if (save.HasGlobalFlag(ZeldaKidnappedSeen)) return 8;
            if (save.HasGlobalFlag(GotMakuSeed)) return 7;
            if (save.HasGlobalFlag(ZeldaVillagersSeen)) return 6;
            if (highest != 0 && count < 5) return save.HasGlobalFlag(ZeldaSavedFromVire) ? 3 : 9;
        }
        return highest >= 7 ? 5 : count >= 5 ? 4 : highest >= 1 ? 3 : 2;
    }
    internal static int SunkenStage(OracleSaveData save)
    {
        if (save.HasGlobalFlag(FinishedGame)) return 4;
        if (save.HasGlobalFlag(ZeldaKidnappedSeen)) return 3;
        int essences = save.HasTreasure(TreasureId.Essence)?save.ReadField("wEssencesObtained"):0;
        return (essences & 0x80) != 0 ? 2 : (essences & 8) != 0 ? 1 : 0;
    }
}
