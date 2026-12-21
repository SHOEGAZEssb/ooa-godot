namespace Oracles;

/// <summary>Treasure appearance modes select initialization before pickup checks.</summary>
public static class TreasureSpawnMode
{
    // constants/common/treasureSpawnModes.s: TREASURE_SPAWN_MODE_INSTANT
    public const int Instant = 0x00;
    // constants/common/treasureSpawnModes.s: TREASURE_SPAWN_MODE_PUFF
    public const int Puff = 0x01;
    // constants/common/treasureSpawnModes.s: TREASURE_SPAWN_MODE_FROM_SCREEN_TOP
    public const int FromScreenTop = 0x02;
    public const int FromUnderwater = 0x04;
    // constants/common/treasureSpawnModes.s: TREASURE_SPAWN_MODE_BURIED
    public const int Buried = 0x05;
    public const int FromChestB = 0x06;
}
