
namespace Oracles;

internal sealed record DungeonKeyUseSpawn(Vector2 Position,TreasureObjectVisualRecord Visual, int? SourceTile = null) : RoomEntitySpawn;
