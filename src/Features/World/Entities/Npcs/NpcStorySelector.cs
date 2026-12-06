namespace Oracles;

[Flags]
internal enum NpcStoryRule { Dialogue = 1, Position = 2, Visibility = 4 }

internal sealed record NpcStorySelector(string Name, int Maximum,
    Func<NpcRecord, OracleSaveData, OracleRuntimeState?, int, int> Evaluate, NpcStoryRule Rules = NpcStoryRule.Dialogue | NpcStoryRule.Position)
{
    internal static readonly NpcStorySelector GlobalFlag = new("global-flag", 255,
        (_, save, _, value) => save.HasGlobalFlag(value) ? value : 0);
    internal static readonly NpcStorySelector CurrentRoomFlag = new("current-room-flag", 255,
        (npc, save, _, value) => save.HasRoomFlag(npc.Group, npc.Room, (byte)value) ? value : 0);

    internal static int InteractionKey(int id, int subId) => (id << 8) | subId;
}
