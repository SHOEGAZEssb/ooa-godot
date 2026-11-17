
namespace Oracles;

internal sealed class SharedEnemyCoreRoomEntity(SharedEnemyCoreCharacter character)
    : RoomEntityAdapter<SharedEnemyCoreCharacter>(character,character.SetTransitionDrawOffset, NativeObjectPool.None), IFixedRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.Advance();
}
