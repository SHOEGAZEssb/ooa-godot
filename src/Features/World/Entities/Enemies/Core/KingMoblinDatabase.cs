
namespace Oracles;

internal sealed class KingMoblinDatabase
{
    public string AssetRoot { get; }

    private readonly Dictionary<string, byte[]> _tables = new();
    private readonly Dictionary<(int, int), ImportedEnemyDefinition> _actors = new();
    private readonly Dictionary<int, int[][]> _minionCursors;
    private readonly Dictionary<int, int[][]> _bossCursors;
    private readonly Dictionary<int, int[][]> _largeBombCursors, _smallBombCursors;
    private readonly Dictionary<int, string> _texts = new();
    internal IReadOnlyDictionary<int, Color[]> Palettes { get; }
    internal KingMoblinDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        var table = GeneratedTable.Load(AssetRoot + "objects/king_moblin_tables.tsv",
            new GeneratedTableSchema("King Moblin native tables", GeneratedTableKeySemantics.Unique,
                ["profile", "values", "source"], ["profile"], headerRequired: true));
        foreach (var row in table.Rows)
            _tables.Add(row.RequiredString(0), Array.ConvertAll(row.SplitRequired(1, ','), v => Convert.ToByte(v, 16)));
        foreach (var (name, count) in new[] { ("speeds",6), ("pickup",6), ("raise",6), ("explosions",4),
            ("minions",8), ("escape-angles",2), ("fuses",4), ("flashes",6),
            ("GLOBALFLAG_MOBLINS_KEEP_DESTROYED",1), ("GLOBALFLAG_16",1), ("ledge",5), ("collision",32), ("defeat-warp",5), ("part-47",8) })
            if (!_tables.TryGetValue(name, out var values) || values.Length != count)
                throw new InvalidOperationException($"ENEMY_KING_MOBLIN $7f: missing source table {name}.");
        table = GeneratedTable.Load(AssetRoot + "objects/king_moblin_actors.tsv",
            new GeneratedTableSchema("King Moblin actors", GeneratedTableKeySemantics.Unique,
                ["id","subid","sprites","tile-base","palette","source-grayscale-inverted","radius-y","radius-x","damage-quarters","health","animations-base64"],
                ["id","subid"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            var record = new ImportedEnemyDefinition(AssetRoot, row.HexByte(0),row.HexByte(1),row.SplitRequired(2,','),
                row.UnsignedDecimal(3),row.UnsignedDecimal(4),row.Boolean01(5),row.UnsignedDecimal(6),
                row.UnsignedDecimal(7),row.UnsignedDecimal(8),row.UnsignedDecimal(9),row.EncodedAnimations(10));
            _actors.Add((record.Id,record.SubId), record);
        }
        if (_actors.Count != 5 || Actor(0x7f).Health != 6)
            throw new InvalidOperationException("ENEMY_KING_MOBLIN $7f: incomplete native actor definitions.");
        _minionCursors = EnemyAnimationPlayer.LoadNativeCursors(AssetRoot, "king_moblin_minion",
            _actors.Values.Where(actor => actor.Id == 0x56).ToDictionary(actor => actor.SubId, actor => actor.Animations));
        _bossCursors = EnemyAnimationPlayer.LoadNativeCursors(AssetRoot, "king_moblin_boss",
            _actors.Values.Where(actor => actor.Id == 0x7f).ToDictionary(actor => actor.SubId, actor => actor.Animations));
        _largeBombCursors = EnemyAnimationPlayer.LoadNativeCursors(AssetRoot, "king_moblin_bomb",
            new Dictionary<int, string[]> { [0] = Actor(PartId.KingMoblinBomb).Animations });
        _smallBombCursors = EnemyAnimationPlayer.LoadNativeCursors(AssetRoot, "king_moblin_bomb",
            new Dictionary<int, string[]> { [0] = Actor(PartId.Bomb).Animations });
        table = GeneratedTable.Load(AssetRoot + "objects/king_moblin_text.tsv",
            new GeneratedTableSchema("King Moblin dialogue", GeneratedTableKeySemantics.Unique,
                ["text-id","message-base64","source"],["text-id"],headerRequired:true));
        foreach(var row in table.Rows) _texts.Add(row.HexWord(0),row.Base64Utf8(1));
        if(_tables.Count!=14 || _texts.Count!=2 || !_texts.ContainsKey(0x2f19) || !_texts.ContainsKey(0x2f1a))
            throw new InvalidOperationException("ENEMY_KING_MOBLIN $7f: unexpected native table or dialogue keys.");
        var palette = OracleGraphicsData.LoadPalette(AssetRoot + "objects/king_moblin_palette.bin",1,6);
        Palettes = new Dictionary<int, Color[]> { [6] = [palette[6,0],palette[6,1],palette[6,2],palette[6,3]] };
    }
    internal byte[] Bytes(string key) => _tables[key];
    internal int SmallBombCollisionType => PartId.Bomb | (Bytes("part-47")[1] & 0x80);
    internal int SmallBombCollisionMode => Bytes("part-47")[1] & 0x7f;
    internal ImportedEnemyDefinition Actor(int id, int subid=0) => _actors[(id,subid)];
    internal int[][] MinionCursors(int subid) => _minionCursors[subid];
    internal int[][] BossCursors => _bossCursors[0];
    internal int[][] BombCursors(bool small) => (small ? _smallBombCursors : _largeBombCursors)[0];
    internal string Text(int id) => _texts[id];
    internal Warp DefeatWarp(int group,int room)
    {
        var row=Bytes("defeat-warp");
        if(row[0]!=0x80 || row[2]!=0 || row[4]!=3)
            throw new InvalidOperationException("kingMoblin.s:kingMoblin_state15@warpDest: unsupported hardcoded warp mode.");
        return new Warp(group,room,-1,0,WarpSourceTransition.FadeOut,
            row[0]&7,row[1],row[3],0,row[2],DirectFadeOut:true);
    }
    internal void ApplyRoomLayout(int group,OracleRoomData room,long tick)
    {
        var row=Bytes("ledge");
        if(group!=row[0] || room.Id!=row[1]) return;
        // roomTileChangesAfterLoad05 writes wRoomLayout only, retaining the
        // already generated wall pixels and wRoomCollisions at $33-$36.
        for(int i=0;i<row[3];i++)
        {
            int packed=row[2]+i;
            var position=new Vector2((packed&15)*16,(packed>>4)*16);
            int previous=room.GetMetatile(position);
            if(previous==row[4]) continue;
            room.SetPositionTileAndCollision(position,row[4],room.Collisions[previous],tick,preserveRenderedTile:true);
        }
    }
}
