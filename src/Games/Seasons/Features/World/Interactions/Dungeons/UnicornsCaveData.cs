namespace Oracles;

internal sealed class UnicornsCaveData
{
    internal static readonly UnicornsCaveData Shared = new();
    internal Vector2 SygerJumpTarget { get; }
    internal (Vector2 Position, int ZFixed) SpikeBall { get; }
    internal (int Group, int Room, int CameraX) Rites { get; }

    private UnicornsCaveData()
    {
        var target = Values("seasonsFunc_0e_5523", 2);
        SygerJumpTarget = new(target[0], target[1]);
        var ball = Values("enemyCode7c@state1", 3);
        SpikeBall = (new(ball[1], ball[0]), (sbyte)ball[2] << 8);
        var room = Values("bank3CutsceneLoadRoomOfRites", 3);
        Rites = (room[1], room[0], room[2]);
    }

    internal Warp RitesExit()
    {
        const string label = "flameOfDestructionCutscene_state1@warpDest";
        return SeasonsOpeningData.DelayedStandingWarp(Rites.Group, Rites.Room, Values(label, 5), label);
    }
    private const int DigdoggerPaletteSlot = 6;
    internal IReadOnlyDictionary<int, Color[]> DigdoggerPalettes { get; } = new Dictionary<int, Color[]>
    {
        [DigdoggerPaletteSlot] = OracleGraphicsData.LoadPaletteColors(
            SeasonsGameContent.AssetRoot + "objects/digdogger_palette.bin", transparentZero: true)
    };

    private readonly Dictionary<string, byte[]> _tables = GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/unicorns_cave.tsv",
        new("Unicorn's Cave", GeneratedTableKeySemantics.Unique, ["label", "values"], ["label"], headerRequired: true))
        .Rows.ToDictionary(r => r.RequiredString(0), r => r.SplitRequired(1, ',').Select(byte.Parse).ToArray());

    internal byte[] Values(string key, int count) => _tables.TryGetValue(key, out var values) && values.Length == count
        ? values : throw new InvalidOperationException($"{key} requires {count} entries.");
}
