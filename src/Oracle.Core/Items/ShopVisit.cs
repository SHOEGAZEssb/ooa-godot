namespace Oracle.Core;

public enum ShopPurchaseStage : byte { Shelf, Carrying, Offer, InsufficientFunds, Receipt, Sold }

/// <summary>One ordinary shop visit, using the native room actors and stock table.</summary>
public sealed class ShopVisit
{
    private readonly RupeeWallet _wallet;
    private readonly LinkVitality _vitality;
    private readonly Action<int>? _heartRefill;

    public ShopOffer Offer { get; }
    public WalkingPosition Shelf { get; }
    public WalkingPosition Keeper { get; }
    public ShopPurchaseStage Stage { get; private set; }

    private ShopVisit(ShopOffer offer, WalkingPosition shelf, WalkingPosition keeper, RupeeWallet wallet, LinkVitality vitality, Action<int>? heartRefill = null)
        => (Offer, Shelf, Keeper, _wallet, _vitality, _heartRefill) = (offer, shelf, keeper, wallet, vitality, heartRefill);

    /// <summary>Admit the ordinary heart refill, independently of the room address.</summary>
    internal static ShopVisit? Admit(IEnumerable<RoomObjectRecord> records, ShopStock stock, RupeeWallet wallet, LinkVitality vitality, Action<int>? heartRefill = null)
    {
        var actors = records.ToArray();
        var keeper = actors.Where(row => row is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x46, Subtype: 0 }).ToArray();
        var items = actors.Where(row => row is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x47 } &&
            stock.Find(row.Subtype) is { Treasure: 0x29, Parameter: > 0 }).ToArray();
        if (keeper.Length != 1 || items.Length != 1 || stock.Find(items[0].Subtype) is not { } offer)
            return null;
        return new(offer, Center(items[0]), Center(keeper[0]), wallet, vitality, heartRefill);

        static WalkingPosition Center(RoomObjectRecord record) => new((ushort)(record.X << 8), (ushort)(record.Y << 8));
    }

    /// <summary>Pick up shelf stock or put it back while still facing the selection area.</summary>
    internal bool TryHandleShelf(WalkingPosition link, int facing)
    {
        if (Stage == ShopPurchaseStage.Shelf)
        {
            if ((uint)facing > 3)
                return false;
            var hand = facing switch
            {
                0 => link with { Y = unchecked((ushort)(link.Y - 0x600)) },
                1 => link with { X = unchecked((ushort)(link.X + 0x500)) },
                2 => link with { Y = unchecked((ushort)(link.Y + 0x500)) },
                _ => link with { X = unchecked((ushort)(link.X - 0x600)) },
            };
            if (!ContactGeometry.Overlaps(hand, Shelf, 13, 13))
                return false;
        }
        else
        {
            var dx = (link.X >> 8) - (Shelf.X >> 8);
            if (Stage != ShopPurchaseStage.Carrying || facing != 0 || (link.Y >> 8) >= 0x3d || dx <= -13 || dx > 13)
                return false;
        }
        Stage = Stage == ShopPurchaseStage.Shelf ? ShopPurchaseStage.Carrying : ShopPurchaseStage.Shelf;
        return true;
    }

    /// <summary>Start the offer when the room interaction admits a talk with the keeper.</summary>
    internal bool TryTalkToKeeper(WalkingPosition link, int facing)
    {
        if (Stage != ShopPurchaseStage.Carrying || (uint)facing > 3)
            return false;
        var (dx, dy) = facing switch { 0 => (0, -10), 1 => (10, 0), 2 => (0, 10), _ => (-10, 0) };
        if (Math.Abs((link.X >> 8) + dx - (Keeper.X >> 8)) >= 20 ||
            Math.Abs((link.Y >> 8) + dy - (Keeper.Y >> 8)) >= 6)
            return false;
        Stage = ShopPurchaseStage.Offer;
        return true;
    }

    /// <summary>Resolve the shop script's yes/no choice without charging a rejected purchase.</summary>
    public void Confirm(bool buy)
    {
        if (Stage != ShopPurchaseStage.Offer)
            return;
        if (!buy)
        {
            Stage = ShopPurchaseStage.Shelf;
            return;
        }
        if (!_wallet.TrySpend(Offer.Price))
        {
            Stage = ShopPurchaseStage.InsufficientFunds;
            return;
        }
        _vitality.Heal(Offer.Parameter);
        _heartRefill?.Invoke(Offer.Parameter);
        Stage = ShopPurchaseStage.Receipt;
    }

    internal void DismissText()
    {
        if (Stage == ShopPurchaseStage.InsufficientFunds)
            Stage = ShopPurchaseStage.Shelf;
        else if (Stage == ShopPurchaseStage.Receipt)
            Stage = ShopPurchaseStage.Sold;
    }
}
