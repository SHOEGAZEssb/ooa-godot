using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D? _shopkeeperArt, _shopHeartArt;
    private Texture2D[] _shopTexts = [];
    private bool _acceptShopOffer;
    internal bool HasShop => _walk.Shop is not null;

    internal void SeedShopFixture()
    {
        _walk.LoadRupees(15);
        _walk.Vitality.QueueHit(new(0xf0, 0, 0, 0, EnemyContact.Body));
        if (_game == Game.Seasons)
            _walk.Inventory.Grant(InventoryItem.Sword, 1);
    }

    internal void EnableImportedShops(ShopStock stock, RoomObjectCatalog objects, byte mode, Stream? artwork)
    {
        _walk.EnableShops(stock, objects, mode);
        if (artwork is null)
            return;
        using var reader = new BinaryReader(artwork, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORHQ\x02"u8))
            throw new InvalidDataException("Unknown ordinary shop artwork.");
        const int size = 32;
        var keeper = reader.ReadBytes(size * size * 4);
        var heart = reader.ReadBytes(size * size * 4);
        if (heart.Length != size * size * 4)
            throw new InvalidDataException("Invalid ordinary shop sprites.");
        _shopkeeperArt = Texture(keeper, size);
        _shopHeartArt = Texture(heart, size);
        _shopTexts = Enumerable.Range(0, 4)
            .Select(_ => ReadRgbTexture(reader, NativeTextbox.Width, NativeTextbox.Height)).ToArray();
        if (artwork.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the ordinary shop artwork.");
    }

    private bool TickShopChoice(ref DPad directions, ref ItemButtons buttons)
    {
        if (_walk.Shop is not { } shop)
            return false;
        var a = Input.IsActionJustPressed(ItemA);
        var b = Input.IsActionJustPressed(ItemB);
        if (shop.Stage == ShopPurchaseStage.Offer)
        {
            if (b)
                _acceptShopOffer = false;
            else if (a)
                shop.Confirm(_acceptShopOffer);
            else if (Input.IsActionJustPressed("ui_left") || Input.IsActionJustPressed("ui_right"))
                _acceptShopOffer = !_acceptShopOffer;
            directions = DPad.None;
            buttons = ItemButtons.None;
            return false;
        }
        return (a || b) && shop.Stage is ShopPurchaseStage.Receipt or ShopPurchaseStage.InsufficientFunds;
    }

    private void ObserveShop(ShopPurchaseStage? previous)
    {
        if (_walk.Shop is not { } shop || shop.Stage == previous)
            return;
        if (shop.Stage == ShopPurchaseStage.Offer)
            _acceptShopOffer = true;
        GD.Print($"LOGICAL_ROOM_SHOP_{shop.Stage.ToString().ToUpperInvariant()} {_game} {_walk.Room.Address} " +
            $"price={shop.Offer.Price} rupees={_walk.Rupees} health={_walk.Vitality.Health} " +
            $"x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
    }

    private string? ShopControls() => _walk.Shop?.Stage switch
    {
        ShopPurchaseStage.Offer => "Left / Right: choose · Z: confirm",
        ShopPurchaseStage.Receipt or ShopPurchaseStage.InsufficientFunds => "Z / X: continue",
        ShopPurchaseStage.Carrying => "Carry the heart to the keeper · Z: talk",
        ShopPurchaseStage.Shelf => "Arrow keys / D-pad · Z / X: pick up heart",
        ShopPurchaseStage.Sold => "Heart refill purchased",
        _ => null,
    };

    private void DrawShop(Vector2 origin, Vector2 link, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.Shop is not { } shop)
            return;
        if (_shopkeeperArt is { } keeper)
            draw(keeper, origin + Point(shop.Keeper) - keeper.GetSize() / 2);
        if (_shopHeartArt is { } heart)
        {
            if (shop.Stage == ShopPurchaseStage.Shelf)
            {
                draw(heart, origin + Point(shop.Shelf) - heart.GetSize() / 2);
                DrawString(ThemeDB.FallbackFont, origin + Point(shop.Shelf) + new Vector2(-4, 10),
                    shop.Offer.Price.ToString(), fontSize: 8);
            }
            else if (shop.Stage is ShopPurchaseStage.Carrying or ShopPurchaseStage.Offer)
                draw(heart, origin + link - new Vector2(0, 13) - heart.GetSize() / 2);
        }
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 154),
            $"Rupees: {_walk.Rupees}  ·  Health: {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}", fontSize: 10);
        var text = shop.Stage switch
        {
            ShopPurchaseStage.Offer => _acceptShopOffer ? 0 : 1,
            ShopPurchaseStage.InsufficientFunds => 2,
            ShopPurchaseStage.Receipt => 3,
            _ => -1,
        };
        if ((uint)text < _shopTexts.Length)
            draw(_shopTexts[text], new Vector2(8, link.Y >= 72 ? 8 : 80));

        static Vector2 Point(WalkingPosition at) => new(at.X >> 8, at.Y >> 8);
    }
}
