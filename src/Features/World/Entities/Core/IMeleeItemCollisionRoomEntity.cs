
namespace Oracles;

internal interface IMeleeItemCollisionRoomEntity
{
    bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds,Vector2 origin,int damage,ICollection<RoomEntitySpawn> spawns);
}
