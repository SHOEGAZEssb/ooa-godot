using System.Collections.Concurrent;

namespace Oracles;

// native properties and animations, independent of species, rooms and story.
internal sealed class EnemyDefinitionDatabase
{
    private static readonly ConcurrentDictionary<string, Lazy<EnemyDefinitionDatabase>> Packs = new(StringComparer.Ordinal);
    internal static EnemyDefinitionDatabase For(string root) => Packs.GetOrAdd(root,
        static key => new Lazy<EnemyDefinitionDatabase>(() => new(key))).Value;
    private readonly Dictionary<(int Id, int SubId), ImportedEnemyDefinition> _definitions = new();
    private readonly Dictionary<int, Dictionary<int, int[][]>> _nativeCursors = new();
    internal IReadOnlyList<int[]> AnimationCursors(int id, int subId) => _nativeCursors[id][subId];
    private readonly byte[] _graphicsHeaders;
    private readonly Dictionary<(int Id,int SubId),byte> _nativeOamFlags = new();
    private readonly byte[] _fixedEnemyOamFlags;
    internal byte? NativeOamFlags(int id,int subId)
    {
        if (_nativeOamFlags.TryGetValue((id,subId),out byte flags)) return flags;
        // Only a source-proven fixed descriptor can be shared across subtypes.
        // Never guess a missing descriptor from a subtype table.
        return (uint)id < (uint)_fixedEnemyOamFlags.Length && _fixedEnemyOamFlags[id] != 0xff
            ? _fixedEnemyOamFlags[id] : null;
    }
    internal string AssetRoot { get; }
    internal byte GraphicsHeader(int id) => _graphicsHeaders[id];
    internal IReadOnlyDictionary<(int Id, int SubId), ImportedEnemyDefinition> Definitions => _definitions;
    internal ImportedEnemyDefinition Get(int id, int subId = 0) => _definitions.TryGetValue((id, subId), out var record)
        ? record : throw new KeyNotFoundException($"{AssetRoot}objects/common_enemies.tsv: native enemy ${id:x2}:${subId:x2} has no imported definition.");

    private EnemyDefinitionDatabase(string root)
    {
        AssetRoot = root;
        _graphicsHeaders = OracleAssetCache.ReadBytes(root + "metadata/enemy_graphics_headers.bin");
        if (_graphicsHeaders.Length != 0x80)
            throw new InvalidOperationException($"{root}: invalid enemyData graphics header count.");
        _fixedEnemyOamFlags = OracleAssetCache.ReadBytes(root + "metadata/enemy_fixed_oam_flags.bin");
        if (_fixedEnemyOamFlags.Length != 0x80 || _fixedEnemyOamFlags.Any(flags => flags != 0xff && flags > 15))
            throw new InvalidOperationException($"{root}: invalid native fixed enemy OAM attributes.");
        var attributes = GeneratedTable.Load(root + "metadata/enemy_oam_flags.tsv",
            new GeneratedTableSchema("native enemy OAM attributes", GeneratedTableKeySemantics.Unique,
                ["id","subid","oam-flags"], ["id","subid"], headerRequired:true));
        foreach (var row in attributes.Rows)
        {
            int flags = row.HexByte(2);
            int id = row.HexByte(0);
            if (id >= _fixedEnemyOamFlags.Length || flags > 15 ||
                (_fixedEnemyOamFlags[id] != 0xff && _fixedEnemyOamFlags[id] != flags) ||
                !_nativeOamFlags.TryAdd((id,row.HexByte(1)),(byte)flags))
                throw row.Invalid(2,"unique complete source OAM flags nibble consistent with the fixed descriptor");
        }
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "objects/common_enemies.tsv",
            new GeneratedTableSchema(
                "common enemy definitions",
                GeneratedTableKeySemantics.Unique,
                [
                    "id", "subid", "sprites", "tile-base", "palette",
                    "source-grayscale-inverted", "radius-y", "radius-x",
                    "damage-quarters", "health", "animations-base64", "raw-damage"
                ],
                ["id", "subid"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            ImportedEnemyDefinition record = new ImportedEnemyDefinition(AssetRoot,
                row.HexByte(0),
                row.HexByte(1),
                row.SplitRequired(2, ','),
                row.UnsignedDecimal(3),
                row.UnsignedDecimal(4),
                row.Boolean01(5),
                row.UnsignedDecimal(6),
                row.UnsignedDecimal(7),
                row.UnsignedDecimal(8),
                row.UnsignedDecimal(9),
                row.EncodedAnimations(10), row.HexByte(11));
            if (!_definitions.TryAdd((record.Id, record.SubId), record))
            {
                throw new InvalidOperationException(
                    $"Duplicate common enemy ${record.Id:x2}:${record.SubId:x2}.");
            }
        }
        if (_definitions.Count == 0) throw new InvalidOperationException($"{root}: empty native enemy definition catalog.");
        foreach (var (id, name) in new (int, string)[]
        {
            (EnemyId.GopongaFlower, "goponga_flower"), (EnemyId.Tektite, "tektite"),
            (EnemyId.Zol, "zol"), (EnemyId.WaterTektite, "water_tektite"),
            (EnemyId.ArrowMoblin, "arrow_moblin"), (EnemyId.Rope, "rope"),
            (EnemyId.MaskedMoblin, "masked_moblin"), (EnemyId.ArrowShroudedStalfos, "arrow_shrouded_stalfos"),
            (EnemyId.Ghini, "ghini"), (EnemyId.Peahat, "peahat"), (EnemyId.Wizzrobe, "wizzrobe")
        })
            _nativeCursors.Add(id, EnemyAnimationPlayer.LoadNativeCursors(root, name,
                _definitions.Values.Where(definition => definition.Id == id)
                    .ToDictionary(definition => definition.SubId, definition => definition.Animations)));
        // These implemented actors have imported definitions in Ages only.
        // Do not require an empty animation table in the other game's pack.
        foreach (var (id, name) in new (int, string)[] { (0x1c, "iron_mask"), (EnemyId.FireKeese, "fire_keese") })
        {
            var definitions = _definitions.Values.Where(definition => definition.Id == id)
                .ToDictionary(definition => definition.SubId, definition => definition.Animations);
            if (definitions.Count != 0)
                _nativeCursors.Add(id, EnemyAnimationPlayer.LoadNativeCursors(root, name, definitions));
        }
    }
}

internal readonly record struct ImportedEnemyDefinition(string AssetRoot, int Id, int SubId, string[] Sprites, int TileBase, int Palette, bool SourceGrayscaleInverted, int RadiusY, int RadiusX, int DamageQuarters, int Health, string[] Animations, int RawDamage = 0);
