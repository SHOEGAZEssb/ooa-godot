
namespace Oracles;

// native collision runs after every object, including interaction scripts.
internal interface IPostObjectLinkContactRoomEntity : ILinkContactEntity
{
    // collision-created effects join the same post-object spawn batch,
    // before a following dialogue or freeze can defer the part handler.
    void CollectContactSpawns(ICollection<RoomEntitySpawn> spawns) { }
}
