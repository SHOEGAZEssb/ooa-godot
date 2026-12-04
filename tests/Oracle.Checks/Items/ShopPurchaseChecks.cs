using Oracle.Core;

internal static class ShopPurchaseChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(2, 0x5e), 0x88, 0x65);
        Verify(Game.Seasons, new(1, 0xa6), 0x44, 0x48);

        void Verify(Game game, LayoutAddress address, byte counterX, byte turnY)
        {
            var name = game.ToString().ToLowerInvariant();
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                : tilesets.SeasonsRoom(address.Group, address.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(props, game, choice).Compose(layout, address.Group >= 4);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walks = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            using var catalogBytes = Open("orob");
            using var stockBytes = Open("orhs");
            var walking = GroundWalking.Read(walks, game);
            var screenEdges = OverworldEdges.Read(edges, game);
            var warpCatalog = WarpCatalog.Read(warps, game);
            var objects = RoomObjectCatalog.Read(catalogBytes, game);
            var stock = ShopStock.Read(stockBytes, game);
            foreach (var (funds, buy) in new[] { (15, true), (15, false), (5, true) })
            {
                var walk = new LogicalRoomWalk(walking, screenEdges, warpCatalog, _ => null, ground, new(0x8000, 0x3800));
                walk.EnableGroundEffects(initialFacing: 0);
                if (game == Game.Seasons)
                {
                    walk.EnableShops(stock, objects);
                    Check(walk.Shop is null, "stock is present without the sword");
                    walk.Inventory.Grant(InventoryItem.Sword, 1);
                }
                walk.LoadRupees(funds);
                walk.Vitality.QueueHit(new(0xf0, 0, 0, 0, EnemyContact.Body));
                walk.EnableShops(stock, objects);
                var shop = walk.Shop ?? throw new InvalidDataException($"{game} ordinary shop missing.");
                Check(shop.Offer == new ShopOffer(10, 0x29, 12, 0x4c), $"unexpected native stock: {shop.Offer}");
                Check(shop.Shelf == new WalkingPosition(0x8000, 0x2800), "shelf position differs");
                walk.Tick(DPad.None);
                walk.Tick(DPad.None, ItemButtons.B);
                Check(shop.Stage == ShopPurchaseStage.Carrying && walk.Vitality.Health == 4, "failed to lift the heart");
                walk.Tick(DPad.None);
                walk.Tick(DPad.None, ItemButtons.B);
                Check(shop.Stage == ShopPurchaseStage.Shelf, "the carried heart didn't return to its shelf");
                walk.Tick(DPad.None);
                walk.Tick(DPad.None, ItemButtons.A);
                Check(shop.Stage == ShopPurchaseStage.Carrying, "failed to lift the returned heart");

                Move(DPad.Down, p => p.Y >> 8 >= turnY);
                Move(game == Game.Ages ? DPad.Right : DPad.Left, p => game == Game.Ages ? p.X >> 8 >= counterX : p.X >> 8 <= counterX);
                if (game == Game.Ages)
                    walk.Tick(DPad.Up);
                walk.Tick(DPad.None, ItemButtons.A);
                Check(shop.Stage == ShopPurchaseStage.Offer && walk.ControlsLocked, $"counter didn't start confirmation at {walk.Position}");
                Check(walk.Rupees == funds && walk.Vitality.Health == 4, "the offer changed funds or health");
                var atCounter = walk.Position;
                walk.Tick(DPad.Down);
                Check(walk.ControlsLocked && walk.Position == atCounter, "the offer didn't block movement");
                shop.Confirm(buy);
                var success = buy && funds >= 10;
                var terminal = success ? ShopPurchaseStage.Receipt : buy ? ShopPurchaseStage.InsufficientFunds : ShopPurchaseStage.Shelf;
                Check(shop.Stage == terminal, $"expected {terminal}, got {shop.Stage}");
                Check(walk.Rupees == funds - (success ? 10 : 0), "incorrect final balance");
                Check(walk.Vitality.Health == (success ? 12 : 4), "incorrect final health");
                shop.Confirm(true);
                Check(walk.Rupees == funds - (success ? 10 : 0), "duplicate confirmation charged twice");
                walk.Tick(DPad.None, itemTextClosed: true);
                Check(shop.Stage == (success ? ShopPurchaseStage.Sold : ShopPurchaseStage.Shelf), "didn't clear the result");

                void Move(DPad direction, Func<WalkingPosition, bool> reached)
                {
                    for (var tick = 0; tick < 180 && !reached(walk.Position); tick++)
                        walk.Tick(direction);
                    Check(reached(walk.Position), $"could not reach counter moving {direction} from {walk.Position}");
                }
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {address}: {failure}");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}
