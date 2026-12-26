using System.Collections.Concurrent;

namespace Oracles;

/// <summary>Selected ROM's shared flying tile state operands and ordered spawn layouts.</summary>
internal sealed class FlyingTileBehaviorProfile
{
    private static readonly ConcurrentDictionary<string, Lazy<FlyingTileBehaviorProfile>> Packs = new(StringComparer.Ordinal);
    internal static FlyingTileBehaviorProfile For(string root) => Packs.GetOrAdd(root, static key => new(() => new(key))).Value;
    internal int InitialSpawnWaitFrames { get; }
    internal int SpawnWaitFrames { get; }
    internal int RiseDeltaZFixed { get; }
    internal int RiseHighByteThreshold { get; }
    internal int ChargeWaitFrames { get; }
    internal int SpeedRaw { get; }
    private readonly byte[] _replacementTiles;
    internal FlyingTileLayout[] Layouts { get; }
    internal byte ReplacementTile(int subId) => _replacementTiles[subId & 0x0f];

    private FlyingTileBehaviorProfile(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/flying_tile.tsv", new("Flying tile state operands",
            GeneratedTableKeySemantics.Unique,
            ["initial-wait", "spawn-wait", "rise-delta", "rise-threshold", "charge-wait", "speed", "replacement-tiles", "source"],
            ["source"], headerRequired: true)).SingleRow();
        InitialSpawnWaitFrames = row.UnsignedDecimal(0);
        SpawnWaitFrames = row.UnsignedDecimal(1);
        RiseDeltaZFixed = row.Decimal(2);
        RiseHighByteThreshold = row.Decimal(3);
        ChargeWaitFrames = row.UnsignedDecimal(4);
        SpeedRaw = row.UnsignedDecimal(5);
        _replacementTiles = Convert.FromHexString(row.RequiredString(6));
        var layouts = GeneratedTable.Load(root + "metadata/flying_tile_layouts.tsv", new("Flying tile layouts",
            GeneratedTableKeySemantics.Unique, ["layout", "child-subid", "positions", "source"], ["layout"], headerRequired: true));
        Layouts = new FlyingTileLayout[layouts.Rows.Count];
        if (_replacementTiles.Length != 5 || Layouts.Length != (OracleAssetPack.GameFor(root) == OracleGame.Ages ? 3 : 4))
            throw new InvalidOperationException($"{root}: invalid native flying tile data extent.");
        for (int i = 0; i < Layouts.Length; i++)
        {
            var entry = layouts.Rows[i];
            int child = entry.HexByte(1);
            byte[] positions = Convert.FromHexString(entry.RequiredString(2));
            if (entry.UnsignedDecimal(0) != i || (child & 0x80) == 0 ||
                (child & 0x0f) >= _replacementTiles.Length || positions.Length == 0 || positions.Contains((byte)0))
                throw entry.Invalid(0, "ordered native flying tile layout with active child subid");
            Layouts[i] = new(child, positions);
        }
    }
}

internal readonly record struct FlyingTileLayout(int ChildSubId, byte[] Positions);
