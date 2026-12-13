
namespace Oracles;

internal interface IRoomEntityLifetime
{
    bool Finished { get; }
    /// <summary>Queue completion effects here. Use <see cref="IRoomEntity.OnRetired"/> for all exits.</summary>
    void OnFinished(ICollection<RoomEntitySpawn> spawns) { }
}
