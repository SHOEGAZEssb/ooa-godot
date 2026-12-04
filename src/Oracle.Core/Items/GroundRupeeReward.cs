namespace Oracle.Core;

/// <summary>Bind the shared floor treasure to the Rupee wallet.</summary>
public sealed class GroundRupeeReward
{
    private readonly GroundTreasure _pickup;
    private readonly RupeeWallet _wallet;
    public const byte ItemObtained = GroundTreasure.ItemObtained;
    public WalkingPosition Treasure => _pickup.Position;
    public bool ProducerActive => _pickup.ProducerActive;
    public byte TreasureState => _pickup.State;
    public int Rupees => _wallet.Balance;
    internal RupeeWallet Wallet => _wallet;
    public byte RoomFlags => _pickup.RoomFlags;
    public bool TextRequested => _pickup.TextRequested;
    public bool TreasureVisible => _pickup.Visible;

    public GroundRupeeReward(WalkingPosition treasure, ushort amount, byte initialFlags, RupeeWallet? wallet = null)
    {
        _wallet = wallet ?? new RupeeWallet();
        _pickup = new(treasure, initialFlags, () => _wallet.Credit(amount));
    }

    public void Tick(WalkingPosition link) => _pickup.Tick(link);
    public void CloseText() => _pickup.CloseText();
    public void Reload() => _pickup.Reload();
}
