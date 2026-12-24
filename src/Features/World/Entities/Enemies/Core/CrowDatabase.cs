using System.Collections.Concurrent;

namespace Oracles;

internal sealed class CrowDatabase
{
    private static readonly ConcurrentDictionary<string, Lazy<CrowDatabase>> Packs = new(StringComparer.Ordinal);
    internal static CrowDatabase For(string root) => Packs.GetOrAdd(root,
        static key => new Lazy<CrowDatabase>(() => new(key))).Value;

    private readonly Dictionary<(int Id, int SubId), CrowRecord> _records = new();
    internal bool TryGet(int id, int subId, out CrowRecord record) => _records.TryGetValue((id, subId), out record);

    private CrowDatabase(string root)
    {
        var table = GeneratedTable.Load(
            root + "objects/crows.tsv",
            new GeneratedTableSchema(
                "Crow definitions",
                GeneratedTableKeySemantics.Unique,
                [
                    "id", "subid", "sprite", "tile-base", "palette", "radius-y",
                    "radius-x", "damage-quarters", "health", "speed-raw",
                    "perched-right", "perched-left", "flight-right", "flight-left"
                ],
                ["id", "subid"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            var definition = new CrowRecord(root,
                row.HexByte(0),
                row.HexByte(1),
                row.RequiredString(2),
                row.UnsignedDecimal(3),
                row.UnsignedDecimal(4),
                row.UnsignedDecimal(5),
                row.UnsignedDecimal(6),
                row.UnsignedDecimal(7),
                row.UnsignedDecimal(8),
                row.UnsignedDecimal(9),
                row.RequiredString(10),
                row.RequiredString(11),
                row.RequiredString(12),
                row.RequiredString(13));
            if (definition.Id is not (EnemyId.Crow or EnemyId.BlueCrow) || definition.SubId is not (0 or 1) ||
                !_records.TryAdd((definition.Id, definition.SubId), definition))
            {
                throw row.Invalid(0, "unique ENEMY_CROW or ENEMY_BLUE_CROW definition");
            }
        }
        if (_records.Count != 4)
        {
            throw new InvalidOperationException(
                $"{table.Path}: expected the ENEMY_CROW and ENEMY_BLUE_CROW $00/$01 definitions.");
        }
    }
}

/// <summary>The perched and flight states have separate left and right animation streams.</summary>
public readonly record struct CrowRecord(string AssetRoot, int Id, int SubId, string SpriteName, int TileBase, int Palette, int CollisionRadiusY, int CollisionRadiusX, int DamageQuarters, int Health, int SpeedRaw, string PerchedRightAnimation, string PerchedLeftAnimation, string FlightRightAnimation, string FlightLeftAnimation);
