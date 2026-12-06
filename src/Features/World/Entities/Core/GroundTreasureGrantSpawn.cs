namespace Oracles;

internal sealed record GroundTreasureGrantSpawn(GroundTreasureGrantRequest Request, byte ZHigh = 0) : RoomEntitySpawn;
