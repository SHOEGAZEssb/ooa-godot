
namespace Oracles;

/// <summary>
/// Imported interaction-initialization predicates which delete room-placed
/// NPCs when their save-backed initialization requirements are not satisfied.
/// Alternative groups are ORed; every condition within one group is ANDed.
/// </summary>
public sealed class NpcVisibilityRuleDatabase
{
    public string AssetRoot { get; }


    private readonly Lookup<int, NpcVisibilityRuleDatabaseRule> _byInteraction =
        new();

    internal int RuleCount { get; private set; }

    public NpcVisibilityRuleDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "objects/npc_visibility.tsv",
            new GeneratedTableSchema(
                "NPC visibility rules",
                GeneratedTableKeySemantics.Grouped,
                [
                    "id", "subid", "var03", "alternative", "kind", "group",
                    "room", "value", "expected-set", "source"
                ],
                ["id", "subid"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            int id = row.HexByte(0);
            int subId = row.HexByte(1);
            int var03 = row.HexByteOrSentinel(2, "*", -1);
            int alternative = row.UnsignedDecimal(3);
            NpcStorySelector? stage = null;
            FlagKind kind = row.RequiredString(4) switch
            {
                "global" => FlagKind.Global,
                "current-room" => FlagKind.CurrentRoom,
                "specific-room" => FlagKind.SpecificRoom,
                "treasure" => FlagKind.Treasure,
                "linked" => FlagKind.Linked,
                "essence" => FlagKind.Essence,
                "wram" => FlagKind.Wram,
                "runtime-equals" => FlagKind.RuntimeEquals,
                "room-id" => FlagKind.RoomId,
                _ => FlagKind.Story
            };
            if (kind == FlagKind.Story) stage = NpcStorySelectors.ForPack(assetRoot, row.RequiredString(4), row, 4, NpcStoryRule.Visibility);
            int group = row.DecimalOrSentinel(5, "-", -1);
            int room = row.HexWordOrSentinel(6, "-", -1);
            int value = row.HexByte(7);
            bool expectedSet = row.Boolean01(8);
            if (alternative < 0 || value is < 0 or > 0xff ||
                kind == FlagKind.Global && value >= OracleSaveData.GlobalFlagCount ||
                kind is FlagKind.CurrentRoom or FlagKind.SpecificRoom && value == 0 ||
                kind == FlagKind.Treasure && value >= 0x80 ||
                kind == FlagKind.Linked && value != 0 ||
                kind == FlagKind.Essence && value == 0 ||
                kind == FlagKind.Wram &&
                    (room is < 0xc5b0 or > 0xcaff || value == 0) ||
                kind == FlagKind.RuntimeEquals &&
                    room is < OracleRuntimeState.WramStart or > OracleRuntimeState.WramEnd ||
                stage is not null && value > stage.Maximum ||
                kind == FlagKind.SpecificRoom && (group is < 0 or > 7 || room is < 0 or > 0xff))
            {
                throw new InvalidOperationException(
                    $"Invalid NPC visibility rule at {row.Path}:{row.LineNumber}.");
            }

            _byInteraction.Add(
                NpcStorySelector.InteractionKey(id, subId),
                new NpcVisibilityRuleDatabaseRule(
                var03, alternative, kind, stage, group, room, value, expectedSet,
                row.RequiredString(9)));
            RuleCount++;
        }
    }

    public bool ShouldShow(
        NpcRecord npc,
        OracleSaveData save,
        OracleRuntimeState runtimeState)
    {
        if (!_byInteraction.TryGetValues(
                NpcStorySelector.InteractionKey(npc.Id, npc.SubId),
                out IReadOnlyList<NpcVisibilityRuleDatabaseRule> rules))
            return true;

        List<NpcVisibilityRuleDatabaseRule> applicable = rules.Where(rule =>
            rule.Var03 < 0 || rule.Var03 == npc.Var03).ToList();
        if (applicable.Count == 0)
            return true;

        return applicable.GroupBy(rule => rule.Alternative).Any(alternative =>
            alternative.All(rule => IsSatisfied(rule, npc, save, runtimeState)));
    }

    private static bool IsSatisfied(
        NpcVisibilityRuleDatabaseRule rule,
        NpcRecord npc,
        OracleSaveData save,
        OracleRuntimeState runtimeState)
    {
        bool set = rule.Kind switch
        {
            FlagKind.Global => save.HasGlobalFlag(rule.Value),
            FlagKind.CurrentRoom => save.HasRoomFlag(
                npc.Group, npc.Room, (byte)rule.Value),
            FlagKind.SpecificRoom => save.HasRoomFlag(
                rule.Group, rule.Room, (byte)rule.Value),
            FlagKind.Treasure => save.HasTreasure(rule.Value),
            FlagKind.Linked => save.IsLinkedGame,
            FlagKind.Essence => (save.ReadField("wEssencesObtained") & rule.Value) != 0,
            FlagKind.Wram => (save.ReadWramByte(rule.Room) & rule.Value) != 0,
            FlagKind.RuntimeEquals =>
                runtimeState.ReadWramByte(rule.Room) == rule.Value,
            FlagKind.RoomId => npc.Room == rule.Value,
            FlagKind.Story => rule.Stage!.Evaluate(npc, save, runtimeState, rule.Value) == rule.Value,
            _ => throw new InvalidOperationException(
                $"Unhandled NPC visibility rule from {rule.Source}.")
        };
        return set == rule.ExpectedSet;
    }

}

internal enum FlagKind
{
    Global,
    CurrentRoom,
    SpecificRoom,
    Treasure,
    Linked,
    Essence,
    Wram,
    RuntimeEquals,
    RoomId,
    Story
}

internal readonly record struct NpcVisibilityRuleDatabaseRule(int Var03, int Alternative, FlagKind Kind, NpcStorySelector? Stage, int Group, int Room, int Value, bool ExpectedSet, string Source);
