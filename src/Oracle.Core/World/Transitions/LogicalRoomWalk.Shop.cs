namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, ShopVisit?>? _findShop;
    public ShopVisit? Shop { get; private set; }

    /// <summary>Bind the native cash stock and room objects independently of shop identity.</summary>
    public void EnableShops(ShopStock stock, RoomObjectCatalog objects, byte mode = 0)
    {
        _findShop = room => ShopVisit.Admit(objects.Select(room.Address.Group, room.Address.Index, mode), stock, _wallet, Vitality, _gashaGrowth.Mature);
        EnterShop();
    }

    /// <summary>Restore the carried rupee balance when starting a session.</summary>
    public void LoadRupees(int balance) => _wallet.Load(balance);

    private bool ShopBlocksControl => Shop?.Stage is ShopPurchaseStage.Offer or
        ShopPurchaseStage.InsufficientFunds or ShopPurchaseStage.Receipt;

    private void EnterShop() => Shop = Room.SideView || warps.Game == Game.Seasons && Inventory.Level(InventoryItem.Sword) == 0
        ? null : _findShop?.Invoke(Room);

    private bool TryShopInput(ItemButtons pressed, bool textClosed)
    {
        if (Shop is not { } shop)
            return false;
        if (ShopBlocksControl)
        {
            if (textClosed)
                shop.DismissText();
            PoseAngle = 0xff;
            ControlsLocked = true;
            return true;
        }

        if (pressed == ItemButtons.None || ControlsLocked || Vitality.Health == 0 || Vitality.Knockback != 0)
            return false;
        if (shop.TryHandleShelf(Position, Facing))
            return true;
        if ((pressed & ItemButtons.A) != 0 && shop.TryTalkToKeeper(Position, Facing))
        {
            PoseAngle = 0xff;
            ControlsLocked = true;
            return true;
        }
        return false;
    }
}
