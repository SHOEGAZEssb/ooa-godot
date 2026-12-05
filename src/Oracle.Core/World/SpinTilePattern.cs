namespace Oracle.Core;

/// <summary>A native terrain gate that requires distinct matching tiles in one sword spin.</summary>
public readonly record struct SpinTilePattern(byte FirstMetatile, byte SecondMetatile, byte RequiredTiles)
{
    internal bool IsValid => FirstMetatile != 0 && SecondMetatile != 0 && RequiredTiles is > 0 and <= 8;
}

internal sealed class SpinTileGate(SpinTilePattern pattern)
{
    private readonly HashSet<byte> _tiles = [];

    internal bool Observe(SwordTerrainHit? terrainHit, bool spinning)
    {
        if (!spinning)
            _tiles.Clear();
        else if (terrainHit is { } hit && (hit.Metatile == pattern.FirstMetatile || hit.Metatile == pattern.SecondMetatile))
            _tiles.Add(hit.Tile);
        return _tiles.Count >= pattern.RequiredTiles;
    }
}
