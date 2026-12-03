namespace Oracle.Core;

/// <summary>A room-owned one-time floor reward. Room flags and wallet outlive actor reloading.</summary>
public sealed class GroundRupeeReward(WalkingPosition treasure, byte amount, byte initialFlags)
{
    public const byte ItemObtained = 0x20;
    private int _producerUpdate;
    public WalkingPosition Treasure { get; } = treasure;
    public bool ProducerActive => _producerUpdate < 2;
    public byte TreasureState { get; private set; }
    public int Rupees { get; private set; }
    public byte RoomFlags { get; private set; } = initialFlags;
    public bool TextRequested { get; private set; }
    public bool TreasureVisible => TreasureState is 1 or 2;

    /// <summary>Run the producer before its spawned item, as in the original interaction pass.</summary>
    public void Tick(WalkingPosition link)
    {
        if (_producerUpdate == 0)
        {
            _producerUpdate = 1;
            if ((RoomFlags & ItemObtained) == 0)
                TreasureState = 1;
            return;
        }

        _producerUpdate = 2;
        if (TreasureState == 3)
        {
            TreasureState = 0;
            return;
        }
        if (TreasureState == 1)
            TreasureState = 2;
        if (TreasureState != 2 || !Touches(link, Treasure))
            return;

        TreasureState = 3;
        Rupees += amount;
        RoomFlags |= ItemObtained;
        TextRequested = true;
    }

    public void CloseText() => TextRequested = false;

    /// <summary>Initialize another visit without clearing the award or the wallet.</summary>
    public void Reload()
    {
        TreasureState = 0;
        TextRequested = false;
        _producerUpdate = 0;
    }

    private static bool Touches(WalkingPosition link, WalkingPosition treasure)
    {
        // Both floor actors have an original six-pixel collision radius.
        return Math.Abs((link.X >> 8) - (treasure.X >> 8)) <= 12 &&
            Math.Abs((link.Y >> 8) - (treasure.Y >> 8)) <= 12;
    }
}
