namespace Oracle.Core;

/// <summary>A room visit's changed metatiles and collision map, isolated from imported content.</summary>
public sealed class RoomTileState(RoomCollision source)
{
    private readonly byte[] _collision = source.Tiles.ToArray();
    private readonly Dictionary<int, byte> _changes = [];

    public int Revision { get; private set; }
    public ReadOnlySpan<byte> Collisions => _collision;
    public IReadOnlyDictionary<int, byte> ChangedTiles => _changes;
    public byte MetatileOr(int tile, byte initial) => _changes.GetValueOrDefault(tile, initial);

    /// <summary>Publish a metatile and its collision together.</summary>
    public void Replace(int tile, byte metatile, byte collision)
    {
        _collision[tile] = collision;
        _changes[tile] = metatile;
        Revision++;
    }
}
