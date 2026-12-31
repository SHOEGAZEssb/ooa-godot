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

    // treasure.s:@m6State0 falls through to the first decrement. Both
    // reserved chest and dynamic treasure owners use this source clock.
    internal static void AdvanceDelayedChestWait(OracleRuntimeState memory, ref int substate, ref int counter)
    {
        if (substate == 0)
        {
            substate = 1;
            memory.SetField("wDisableLinkCollisionsAndMenu", 1);
            counter = 15;
        }
        if (substate == 1) counter--;
    }

    // @setLinkAnimationAndDeleteIfTextClosed uses a two-handed pose and
    // objectTakePositionWithOffset copies high coordinate bytes.
    internal static Vector2 BeginDelayedChestHold(Player player)
    {
        player.RequestGetItemState(0x81);
        var memory = player.Inventory.RuntimeState;
        memory.SetField("wDisabledObjects", (byte)(memory.ReadField("wDisabledObjects") | 1));
        return OracleObjectMath.ToPixelPosition(player.PrecisePosition) + new Vector2(0, -14);
    }
}
