namespace Oracles;

internal sealed class SeasonsDungeonScriptDispatch
{
    internal enum Handler { Unbound, TriggerChest, MinibossReward, BossReward, DisappearingChest,
        BossStairs, MinibossStairs, StatuePuzzle, HallwayTrap, EssenceDoor }
    internal readonly record struct Entry(Handler Kind, Vector2I Heart, string Script);
    private readonly Dictionary<(int Dungeon, int SubId), Entry> _entries = [];

    internal SeasonsDungeonScriptDispatch(string root)
    {
        var table = GeneratedTable.Load(root + "objects/dungeon_script_dispatch.tsv",
            new("interactionCode20@scriptTable", GeneratedTableKeySemantics.Unique,
                ["dungeon", "subid", "handler", "heart-y", "heart-x", "script"], ["dungeon", "subid"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            string handler = row.RequiredString(2);
            if (!Enum.TryParse<Handler>(handler, out var kind) || kind.ToString() != handler || !Enum.IsDefined(kind))
                throw row.Invalid(2, "a known dungeon script handler");
            Vector2I heart = default;
            if (kind is Handler.BossReward or Handler.BossStairs) heart = new(row.HexByte(4), row.HexByte(3));
            else if (row.String(3) != "-" || row.String(4) != "-") throw row.Invalid(3, "coordinates only for a boss reward");
            _entries.Add((row.HexByte(0), row.HexByte(1)), new(kind, heart, row.RequiredString(5)));
        }
    }

    internal Entry Resolve(int dungeon, NativeObjectInstruction source) =>
        _entries.TryGetValue((dungeon, source.SubId), out var entry) ? entry :
            throw new NotSupportedException($"{source.Source}: no imported dungeon ${dungeon:x2} INTERAC $20:${source.SubId:x2} script.");
}
