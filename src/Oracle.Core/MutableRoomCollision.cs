namespace Oracle.Core;

/// <summary>Room-local collision changes, isolated from the imported entrance snapshot.</summary>
internal sealed class MutableRoomCollision(RoomCollision source)
{
    private readonly byte[] _tiles = source.Tiles.ToArray();

    public ReadOnlySpan<byte> Tiles => _tiles;

    public void Replace(int tile, byte collision) => _tiles[tile] = collision;
}
