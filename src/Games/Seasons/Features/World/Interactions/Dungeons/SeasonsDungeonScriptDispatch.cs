namespace Oracles;

internal sealed class SeasonsDungeonScriptDispatch
{
    internal enum Handler { Unbound, TriggerChest, Program }
    internal readonly record struct Entry(Handler Kind, string Script);
    private readonly Dictionary<(int Dungeon, int SubId), Entry> _entries = [];

    private readonly Dictionary<string, IReadOnlyList<CutsceneCommand>> _programs;
    internal readonly (byte Position, byte Tile)[] Statues;
    internal readonly byte[] RandomArmosPositions;

    internal SeasonsDungeonScriptDispatch(string root)
    {
        _programs = new(CutsceneCommandCatalog.LoadPrograms(root + "cutscenes/dungeon_scripts.tsv"), StringComparer.Ordinal);
        foreach (var program in CutsceneCommandCatalog.LoadPrograms(root + "cutscenes/disappearing_chest.tsv"))
            _programs.Add(program.Key, program.Value);
        var armos = GeneratedTable.Load(root + "objects/explorers_crypt_armos.tsv",
            new("D7randomlyPlaceNonEnemyArmos", GeneratedTableKeySemantics.Unique,
                ["positions","source"], ["source"], headerRequired:true)).Rows.Single();
        RandomArmosPositions = armos.SplitRequired(0, ',').Select(byte.Parse).ToArray();
        if (RandomArmosPositions.Length != 8) throw armos.Invalid(0, "eight native Armos positions");
        var statues = GeneratedTable.Load(root + "objects/poison_moth_statues.tsv",
            new("D3StatuePuzzleCheck", GeneratedTableKeySemantics.Unique,
                ["position", "tile"], ["position"], headerRequired: true));
        Statues = statues.Rows.Select(row => ((byte)row.HexByte(0), (byte)row.HexByte(1))).ToArray();
        if (Statues.Length != 6) throw new InvalidOperationException($"{statues.Path}: expected six statue comparisons.");

        var table = GeneratedTable.Load(root + "objects/dungeon_script_dispatch.tsv",
            new("interactionCode20@scriptTable", GeneratedTableKeySemantics.Unique,
                ["dungeon", "subid", "handler", "script"], ["dungeon", "subid"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            string handler = row.RequiredString(2);
            if (!Enum.TryParse<Handler>(handler, out var kind) || kind.ToString() != handler || !Enum.IsDefined(kind))
                throw row.Invalid(2, "a known dungeon script handler");
            var entry = new Entry(kind, row.RequiredString(3));
            if (kind == Handler.Program && !_programs.ContainsKey(entry.Script))
                throw row.Invalid(3, "an imported INTERAC $20 program");
            _entries.Add((row.HexByte(0), row.HexByte(1)), entry);
        }
    }

    internal IReadOnlyList<CutsceneCommand> Commands(Entry entry) =>
        _programs[entry.Script];

    internal Entry Resolve(int dungeon, NativeObjectInstruction source) =>
        _entries.TryGetValue((dungeon, source.SubId), out var entry) ? entry :
            throw new NotSupportedException($"{source.Source}: no imported dungeon ${dungeon:x2} INTERAC $20:${source.SubId:x2} script.");
}
