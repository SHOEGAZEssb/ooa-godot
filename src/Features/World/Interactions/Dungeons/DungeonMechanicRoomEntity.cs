
namespace Oracles;

internal abstract partial class DungeonMechanicRoomEntity : Node2D, IRoomEntity
{
    public Node2D Node => this;
    public NativeObjectPool NativePool { get; }

    protected DungeonMechanicRoomEntity(
        DungeonMechanicDatabaseRecord record,
        string name, NativeObjectPool nativePool)
        : this(record.PackedPosition, name, nativePool)
    {
    }

    protected DungeonMechanicRoomEntity(int packedPosition, string name, NativeObjectPool nativePool)
    {
        Name = name;
        NativePool = nativePool;
        Position = PositionFromPacked(packedPosition);
    }

    public void SetTransitionDrawOffset(Vector2 offset)
    {
        // These interactions are invisible and mutate the room tilemap only.
        // Destination room entities are frozen until scrolling completes.
    }

    internal static Vector2 PositionFromPacked(int packedPosition) => new(
        (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
}
