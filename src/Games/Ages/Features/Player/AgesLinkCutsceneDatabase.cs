
namespace Oracles;

internal sealed class AgesLinkCutsceneDatabase
{
    private readonly NewGameIntroDatabase _frames=NewGameIntroDatabase.For(AgesGameContent.AssetRoot);
    private readonly Dictionary<int,int> _loops=[];
    private readonly Dictionary<int, IReadOnlyList<LinkCutsceneWaypoint>> _paths = [];
    internal static AgesLinkCutsceneDatabase Shared {get;}=new();
    private AgesLinkCutsceneDatabase()
    {
        foreach(var row in GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/link_cutscene_loops.tsv",new("Ages cutscene Link animation loops",GeneratedTableKeySemantics.Unique,
            ["index","loop-start","source"],["index"],headerRequired:true)).Rows)
        {
            int index=row.HexByte(0),loop=row.Decimal(1);
            if(loop>=Frames(index).Length)throw row.Invalid(1,"native animation loop frame");
            _loops.Add(index,loop);
        }
        if(_loops.Count!=13)throw new InvalidOperationException("specialObject08AnimationDataPointers: incomplete bound Ages cutscene Link animations.");

        // linkCutscene_updateAngleOnPath reads axis/target pairs terminated by $ff.
        foreach (var row in GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/link_cutscene_paths.tsv",
            new("Ages cutscene Link paths", GeneratedTableKeySemantics.Unique,
                ["profile", "values", "source"], ["profile"], headerRequired: true)).Rows)
        {
            int path = row.HexByte(0);
            byte[] data = Array.ConvertAll(row.SplitRequired(1, ','), value => Convert.ToByte(value, 16));
            if (data.Length < 3 || (data.Length & 1) == 0 || data[^1] != 0xff)
                throw row.Invalid(1, "axis/target pairs ending in $ff");
            var waypoints = new List<LinkCutsceneWaypoint>();
            for (int i = 0; i < data.Length - 1; i += 2)
            {
                if (data[i] > 1) throw row.Invalid(1, "axis $00 or $01");
                waypoints.Add(new(data[i] == 1, data[i + 1]));
            }
            _paths.Add(path, waypoints.AsReadOnly());
        }
        if (_paths.Count != 3 || !_paths.ContainsKey(0) || !_paths.ContainsKey(1) || !_paths.ContainsKey(2))
            throw new InvalidOperationException("linkCutscene_updateAngleOnPath: missing native path.");
    }
    internal ObjectSpriteFrame[] Frames(int animation)=>_frames.SpriteFrames($"link-cutscene-{animation:x2}");
    internal int Loop(int animation)=>_loops[animation];
    internal IReadOnlyList<LinkCutsceneWaypoint> Path(int index) => _paths[index];
}

internal readonly record struct LinkCutsceneWaypoint(bool Horizontal, byte Target);
