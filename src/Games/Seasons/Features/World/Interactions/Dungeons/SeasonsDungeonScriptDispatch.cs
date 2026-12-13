namespace Oracles;

internal sealed class SeasonsDungeonScriptDispatch
{
    internal enum Handler { Unbound, TriggerChest, MinibossReward, BossReward, DisappearingChest,
        Program }
    internal readonly record struct Entry(Handler Kind, Vector2I Heart, string Script);
    private readonly Dictionary<(int Dungeon, int SubId), Entry> _entries = [];

    private readonly Dictionary<string, IReadOnlyList<CutsceneCommand>> _programs;
    internal readonly (byte Position, byte Tile)[] Statues;

    internal SeasonsDungeonScriptDispatch(string root)
    {
        _programs = CutsceneCommandCatalog.LoadPrograms(root + "cutscenes/poison_moth.tsv");
        foreach (var program in CutsceneCommandCatalog.LoadPrograms(root + "cutscenes/disappearing_chest.tsv"))
            _programs.Add(program.Key, program.Value);
        var statues = GeneratedTable.Load(root + "objects/poison_moth_statues.tsv",
            new("D3StatuePuzzleCheck", GeneratedTableKeySemantics.Unique,
                ["position", "tile"], ["position"], headerRequired: true));
        Statues = statues.Rows.Select(row => ((byte)row.HexByte(0), (byte)row.HexByte(1))).ToArray();
        if (Statues.Length != 6) throw new InvalidOperationException($"{statues.Path}: expected six statue comparisons.");

        var table = GeneratedTable.Load(root + "objects/dungeon_script_dispatch.tsv",
            new("interactionCode20@scriptTable", GeneratedTableKeySemantics.Unique,
                ["dungeon", "subid", "handler", "heart-y", "heart-x", "script"], ["dungeon", "subid"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            string handler = row.RequiredString(2);
            if (!Enum.TryParse<Handler>(handler, out var kind) || kind.ToString() != handler || !Enum.IsDefined(kind))
                throw row.Invalid(2, "a known dungeon script handler");
            Vector2I heart = default;
            if (kind == Handler.BossReward) heart = new(row.HexByte(4), row.HexByte(3));
            else if (row.String(3) != "-" || row.String(4) != "-") throw row.Invalid(3, "coordinates only for a boss reward");
            _entries.Add((row.HexByte(0), row.HexByte(1)), new(kind, heart, row.RequiredString(5)));
        }
    }

    internal IReadOnlyList<CutsceneCommand> Commands(Entry entry) =>
        _programs.TryGetValue(entry.Script, out var commands) ? commands :
            throw new InvalidOperationException($"INTERAC $20: missing imported program {entry.Script}.");

    internal Entry Resolve(int dungeon, NativeObjectInstruction source) =>
        _entries.TryGetValue((dungeon, source.SubId), out var entry) ? entry :
            throw new NotSupportedException($"{source.Source}: no imported dungeon ${dungeon:x2} INTERAC $20:${source.SubId:x2} script.");
}
