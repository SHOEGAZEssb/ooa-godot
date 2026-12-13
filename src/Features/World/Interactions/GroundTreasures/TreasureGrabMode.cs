namespace Oracles;

/// <summary>Treasure pickup rules are independent of how the object appears.</summary>
public static class TreasureGrabMode
{
    // constants/common/treasureSpawnModes.s: TREASURE_GRAB_MODE_NO_CHANGE
    public const int NoChange = 0x00;
    // constants/common/treasureSpawnModes.s: TREASURE_GRAB_MODE_1_HAND
    public const int OneHand = 0x01;
    // constants/common/treasureSpawnModes.s: TREASURE_GRAB_MODE_2_HAND
    public const int TwoHands = 0x02;
    // constants/common/treasureSpawnModes.s: TREASURE_GRAB_MODE_SPIN_SLASH
    public const int SpinSlash = 0x03;
}
