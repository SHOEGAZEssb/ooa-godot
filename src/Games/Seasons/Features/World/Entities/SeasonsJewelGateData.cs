namespace Oracles;

// jewelHelper.s and jewel.s: placement, insertion and gate-opening operands.
internal sealed class SeasonsJewelGateData
{
    internal static readonly SeasonsJewelGateData Shared = new();

    internal readonly record struct JewelSocket(int X, int Treasure);
    internal readonly record struct GateTile(byte Position, byte OpenTile, byte ClosedTile, int Interleave);
    internal IReadOnlyList<JewelSocket> Sockets { get; }
    internal IReadOnlyList<GateTile> Tiles { get; }
    internal IReadOnlyList<Vector2> Puffs { get; }
    internal IReadOnlyList<Vector2> Graphics { get; }

    private SeasonsJewelGateData()
    {
        var table = GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/jewel_gate.tsv",
            new("Tarm jewel gate", GeneratedTableKeySemantics.Unique, ["label", "values"], ["label"], headerRequired: true))
            .Rows.ToDictionary(row => row.RequiredString(0), row => row.SplitRequired(1, ',').Select(byte.Parse).ToArray());
        byte[] Read(string label, int count) => table.TryGetValue(label, out byte[]? values) && values.Length == count
            ? values : throw new System.IO.InvalidDataException($"Tarm jewel gate: {label} requires {count} values.");
        var sockets = Read("interactionCode90@jewelPositions", 9);
        if (sockets[^1] != 0) throw new System.IO.InvalidDataException("Tarm jewel gate: missing socket terminator.");
        Sockets = Enumerable.Range(0, 4).Select(i => new JewelSocket(sockets[2 * i], sockets[2 * i + 1])).ToArray();
        var tiles = Read("interactionCode90@gateOpenTiles", 16);
        Tiles = Enumerable.Range(0, 4).Select(i => new GateTile(tiles[i * 4], tiles[i * 4 + 1], tiles[i * 4 + 2], tiles[i * 4 + 3])).ToArray();
        var puffs = Read("interactionCode90@puffPositions", 16);
        Puffs = Enumerable.Range(0, 8).Select(i => new Vector2(puffs[2 * i + 1], puffs[2 * i])).ToArray();
        int y = Read("interactionCode92@state0", 1)[0];
        Graphics = Read("interactionCode92@xPositions", 4).Select(x => new Vector2(x, y)).ToArray();
    }
}
