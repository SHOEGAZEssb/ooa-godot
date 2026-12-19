using System.Collections.Concurrent;

namespace Oracles;

internal readonly record struct EnemyCoverSettings(int SubId, byte Tile, int Mode, int Debris, bool AllowsGrab);

internal sealed class EnemyCoverData
{
    private static readonly ConcurrentDictionary<string, EnemyCoverData> Packs = new(StringComparer.Ordinal);
    internal static EnemyCoverData For(string assetRoot) => Packs.GetOrAdd(assetRoot, static root => new(root));

    internal readonly record struct Variant(byte Tile, int Mode, int Debris);
    private readonly Variant[] _variants = new Variant[4];
    internal Variant this[int subId] => _variants[subId];
    internal ImportedEnemyDefinition Stats { get; }
    internal int RockMode { get; }
    internal bool BeetleAllowsGrab { get; }
    internal bool ScrubAllowsGrab { get; }

    private EnemyCoverData(string root)
    {
        // all $58 variants share extraEnemyData $0a with $1b:$00.
        Stats = EnemyDefinitionDatabase.For(root).Get(EnemyId.SpinyBeetle) with { Id = EnemyId.BushOrRock };
        var operands = GeneratedTable.Load(root + "metadata/enemy_cover_operands.tsv", new(
            "ENEMY $58 cover operands", GeneratedTableKeySemantics.Ordered,
            ["rock-mode", "beetle-var03", "scrub-var03", "source"], headerRequired: true)).SingleRow();
        _ = operands.RequiredString(3);
        RockMode = operands.Decimal(0, 0, byte.MaxValue);
        // bushOrRock.s state 8 tests parent.var03 bit 7. Only the low height bits vary while attached.
        const int grabMask = 0x80;
        BeetleAllowsGrab = (operands.Decimal(1, 0, byte.MaxValue) & grabMask) != 0;
        ScrubAllowsGrab = (operands.Decimal(2, 0, byte.MaxValue) & grabMask) != 0;

        string path = root + "metadata/spiny_beetle_covers.tsv";
        var table = GeneratedTable.Load(path, new GeneratedTableSchema(
            "ENEMY $58 covers", GeneratedTableKeySemantics.Unique,
            ["subid", "mode", "tile", "debris", "source"], ["subid"], headerRequired: true));
        int index = 0;
        foreach (var row in table.Rows)
        {
            if (index >= _variants.Length || row.HexByte(0) != index)
                throw new InvalidOperationException($"{path} expected ENEMY $58:${index:x2}.");
            _ = row.RequiredString(4);
            int debris = row.HexByte(3);
            if (debris is not (InteractionId.GrassDebris or InteractionId.RockDebris))
                throw row.Invalid(3, "ENEMY $58 debris interaction $00 or $06");
            _variants[index++] = new((byte)row.HexByte(2), row.HexByte(1), debris);
        }
        if (index != _variants.Length)
            throw new InvalidOperationException($"{path} requires all four ENEMY $58 variants.");
    }
}
