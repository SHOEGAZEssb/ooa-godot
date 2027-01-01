using System.Text;

namespace Oracles;

internal sealed class GoronCaveDatabase
{
    private static readonly Lazy<GoronCaveDatabase> LazyShared = new(() => new());
    internal static GoronCaveDatabase Shared => LazyShared.Value;
    internal IReadOnlyList<CutsceneCommand> Commands { get; } =
        CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/goron_cave_commands.tsv");
    private readonly Dictionary<string, GeneratedTableRow> _rows = new();
    private readonly Dictionary<(int, int), NpcRecord> _effects = new();
    private readonly Dictionary<string, int[]> _tables = new();
    private readonly int[][] _danceAnimationCursors = new int[9][];
    private readonly Dictionary<int, int> _supportScriptCursors = new();

    private GoronCaveDatabase()
    {
        var table = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/goron_cave_data.tsv",
            new GeneratedTableSchema("Goron cave", GeneratedTableKeySemantics.Unique,
                ["kind", "id", "value", "position"], ["kind", "id"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            _rows.Add(row.RequiredString(0) + ":" + row.RequiredString(1), row);
            if (row.RequiredString(0) == "bytes")
                _tables.Add(row.RequiredString(1), row.RequiredString(2).Split(',')
                    .Select(value => Convert.ToInt32(value, 16)).ToArray());
        }
        var cursorTable = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/goron_dance_animation_cursors.tsv",
            new GeneratedTableSchema("Goron dance source animation cursors", GeneratedTableKeySemantics.Unique,
                ["animation", "frame", "cursor"], ["animation", "frame"], headerRequired: true));
        for (int index = 0; index < _danceAnimationCursors.Length; index++)
        {
            var frames = cursorTable.Rows.Where(r => r.UnsignedDecimal(0) == index)
                .OrderBy(r => r.UnsignedDecimal(1)).ToArray();
            if (frames.Length == 0) throw new InvalidOperationException($"Missing Goron animation {index} source cursor.");
            _danceAnimationCursors[index] = frames.Select((r, frame) =>
                r.UnsignedDecimal(1) == frame && r.HexWord(2) is >= 0x4000 and <= 0x7fff
                    ? r.HexWord(2) : throw r.Invalid(2, "ordered native animation cursor")).ToArray();
        }
        if (cursorTable.Rows.Count != _danceAnimationCursors.Sum(a => a.Length))
            throw new InvalidOperationException("Unexpected Goron dance animation cursor rows.");
        var supportCursors = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/goron_support_script_cursors.tsv",
            new GeneratedTableSchema("Goron supporting dancer source script cursor", GeneratedTableKeySemantics.Unique,
                ["index", "cursor"], ["index"], headerRequired: true));
        foreach (var row in supportCursors.Rows)
        {
            int index = row.UnsignedDecimal(0), cursor = row.HexWord(1);
            if (index >= Commands.Count || Commands[index].Source.Script != "goron_subid01Script" || cursor is < 0x4000 or > 0x7fff)
                throw row.Invalid(1, "native support dancer command cursor");
            _supportScriptCursors.Add(index, cursor);
        }
        if (_supportScriptCursors.Count != Commands.Count(c => c.Source.Script == "goron_subid01Script"))
            throw new InvalidOperationException("Missing native Goron support script continuation address.");
        var effects = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/goron_cave_effects.tsv",
            new GeneratedTableSchema("Goron effects", GeneratedTableKeySemantics.Unique,
                ["id", "subid", "sprite", "tile-base", "palette", "animation"], ["id", "subid"], headerRequired: true));
        foreach (var row in effects.Rows)
        {
            int id = row.HexByte(0), sub = row.HexByte(1);
            string animation = row.RequiredString(5);
            _effects.Add((id, sub), new(5,0xc3,id,sub,0,0,0,0,row.RequiredString(2),
                row.HexByte(3),row.HexByte(4),0,false,animation,animation,animation,animation,"",
                NpcImplementationClassification.EventOwned));
        }
    }

    internal int Entry(string script) => _rows["entry:" + script].UnsignedDecimal(2);
    internal string ExtraSprite(int id) => _rows[$"extra-sprite:{id:x2}"].RequiredString(2);
    internal string Reward(int id,int subid) => _rows[$"reward:{id:x2}:{subid:x2}"].RequiredString(2);
    internal NpcRecord Effect(int id, int sub) => _effects[(id, sub)];
    internal int[] Bytes(string key) => _tables[key];
    internal (int X, int Y, int Direction) LinkPlacement(string helper)
    {
        int[] values = Bytes("placement-" + helper);
        if (values.Length != 3 || values[2] is < 0 or > 3)
            throw new InvalidOperationException($"Invalid native Goron placement {helper}.");
        return (values[0], values[1], values[2]);
    }
    internal int[] DanceAnimationCursors(int index) => _danceAnimationCursors[index];
    internal int SupportScriptCursor(int index) => _supportScriptCursors[index];
    internal string Animation(int id, int animation) => _rows[$"animation:{id:x2}:{animation}"].RequiredString(2);

    // npcFaceLinkAndAnimate selects the four directions starting at var37.
    // Godot stores the actual four imported strips in its rendering record.
    // Recover that effective base only if all four real selections uniquely match.
    internal int? SupportFacingAnimationBase(NpcRecord record)
    {
        int? match = null;
        for (int first = 0; first + 3 < _danceAnimationCursors.Length; first++)
        {
            if (!Matches(first, record.UpAnimation) || !Matches(first + 1, record.RightAnimation) ||
                !Matches(first + 2, record.DownAnimation) || !Matches(first + 3, record.LeftAnimation)) continue;
            if (match.HasValue) return null;
            match = first;
        }
        return match;

        bool Matches(int index, string animation) =>
            _rows.TryGetValue($"animation:{record.Id:x2}:{index}", out var row) &&
            row.RequiredString(2) == animation;
    }
    internal (string Message, int Position) Text(int id)
    {
        var row = _rows[$"text:{id:x4}"];
        return (Encoding.UTF8.GetString(Convert.FromBase64String(row.RequiredString(2))), row.UnsignedDecimal(3));
    }
    internal NpcRecord Actor(int id, int subid, int x, int y)
    {
        var row = _rows[$"sprite:{id:x2}"];
        return new(5, 0xc3, id, subid, y, x, 0, 0, row.RequiredString(2),
            row.UnsignedDecimal(3), Bytes($"palette-{id:x2}")[0], 2, true, Animation(id, 0), Animation(id, 1),
            Animation(id, 2), Animation(id, 3), "", NpcImplementationClassification.EventOwned);
    }
    internal NpcRecord BombRecord => new(0,0,AgesInteractionId.ForestFairy,0,0,0,0,0,
        _rows["sprite:49"].RequiredString(2),0x10,4,0,false,
        Animation(0x49,0),Animation(0x49,0),Animation(0x49,0),Animation(0x49,0),"",
        NpcImplementationClassification.EventOwned);
    internal NpcRecord BombExplosionRecord => Effect(0x49,1);
}
