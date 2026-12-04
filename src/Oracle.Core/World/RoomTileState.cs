namespace Oracle.Core;

/// <summary>A room visit's changed metatiles and collision map, isolated from imported content.</summary>
public sealed class RoomTileState(RoomCollision source)
{
    private readonly byte[] _collision = source.Tiles.ToArray();
    private readonly Dictionary<int, byte> _changes = [];
    private readonly Dictionary<int, byte> _logicalOverrides = [];
    private RoomTerrain? _terrainOverride;
    private readonly List<GrassDebris> _grassDebris = [];

    /// <summary>Cut-grass interactions currently owned by this visit.</summary>
    public IReadOnlyList<GrassDebris> CutGrass => _grassDebris;

    public int Revision { get; private set; }
    public ReadOnlySpan<byte> Collisions => _collision;
    public IReadOnlyDictionary<int, byte> ChangedTiles => _changes;
    public byte MetatileOr(int tile, byte initial)
        => _logicalOverrides.GetValueOrDefault(tile, _changes.GetValueOrDefault(tile, initial));

    /// <summary>Change collision and gameplay lookup without redrawing the background.</summary>
    internal void ReplaceLogical(int tile, byte metatile, byte collision)
    {
        _collision[tile] = collision;
        _logicalOverrides[tile] = metatile;
    }

    internal static WalkingPosition CellCenter(int cell)
        => new((ushort)(((cell & 15) * 16 + 8) << 8), (ushort)(((cell >> 4) * 16 + 8) << 8));

    internal void EmitGrassDebris(WalkingPosition center) => _grassDebris.Add(new(center));

    internal void TickDebris()
    {
        for (var index = _grassDebris.Count - 1; index >= 0; index--)
        {
            var debris = _grassDebris[index];
            if (debris.Age == GrassDebris.TerminalAge)
                _grassDebris.RemoveAt(index);
            else
                _grassDebris[index] = debris with { Age = debris.Age + 1 };
        }
    }

    internal RoomTerrain? EffectiveTerrain(RoomTerrain? original) => _terrainOverride ?? original;

    internal void ReplaceTerrain(RoomTerrain original, int tile, byte metatile, byte collision, LinkTerrain surface)
    {
        Replace(tile, metatile, collision);
        _terrainOverride = (_terrainOverride ?? original).Replace(tile, surface);
    }

    /// <summary>Publish a metatile and its collision together.</summary>
    public void Replace(int tile, byte metatile, byte collision)
    {
        _collision[tile] = collision;
        _logicalOverrides.Remove(tile);
        _changes[tile] = metatile;
        Revision++;
    }
}
