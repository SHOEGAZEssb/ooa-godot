namespace Oracle.Core;

/// <summary>Native placement context: an edge scroll, an explicit warp landing, or no known entrance.</summary>
public readonly record struct EnemyRoomArrival
{
    private EnemyRoomArrival(ScreenEdge? edge, byte? warpTile) => (Edge, WarpTile) = (edge, warpTile);

    public ScreenEdge? Edge { get; }
    public byte? WarpTile { get; }
    internal bool Known => Edge is not null || WarpTile is not null;

    public static EnemyRoomArrival FromScroll(ScreenEdge direction) => new(direction, null);
    public static EnemyRoomArrival FromWarp(byte tile) => new(null, tile);
}
