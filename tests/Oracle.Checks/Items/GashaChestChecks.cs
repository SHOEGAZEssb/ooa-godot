using System.Security.Cryptography;
using Oracle.Core;

internal static class GashaChestChecks
{
    internal static void Verify(string directory)
    {
        foreach (var stock in new byte[] { 9, 99 })
        {
            FiredTorchRouteChecks.Verify(directory, stock);
            VerifySeasons(stock);
        }

        void VerifySeasons(byte stock)
        {
            const Game game = Game.Seasons;
            var address = new LayoutAddress(4, 0x44);
            using var tilePack = Open("orat");
            var choice = RoomTilesetCatalog.Read(tilePack, game).SeasonsRoom(4, address.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collision, terrain) = MetatileProperties.Read(metatileBytes, game, choice).Compose(layout, true);
            using var entries = Open("orad");
            var placement = RoomEntryCatalog.Read(entries, game).ChestIn(4, address.Index)
                ?? throw new InvalidDataException("Seasons Poison Moth's Lair Gasha chest was not imported.");
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, ground, RoomTileState.CellCenter(0x96));
            walk.EnableGroundEffects(initialFacing: 0);
            VerifyAward(directory, game, walk, new(placement, layout.TileAt(6, 8), choice.DungeonIndex),
                stock, expectedPosition: new(104 << 8, 146 << 8), (DPad.Up, 12));

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, "seasons" + infix + "." + extension));
        }
    }

    internal static void VerifyAward(string directory, Game game, LogicalRoomWalk walk, RoomChestAdmission admission,
        byte stock, WalkingPosition expectedPosition, params (DPad Input, int Updates)[] approach)
    {
        var address = walk.Room.Address;
        var placement = admission.Placement;
        Check(placement.GashaSeedCount == 1 && placement.SpawnMode == 3 && placement.TextId == 0x044b &&
            placement.Graphics == 0x0d, "imported item");
        walk.EnableChests(_ => admission);
        walk.Inventory.AddGashaSeeds(stock);
        var equipped = (walk.Inventory.A, walk.Inventory.B);
        foreach (var (input, updates) in approach)
        for (var tick = 0; tick < updates; tick++)
            walk.Tick(input);
        Check(walk.Position == expectedPosition && walk.Facing == 0, "walk-up to the chest");

        var awarded = Math.Min(99, stock + 1);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        for (var tick = 0; tick < 34; tick++)
        {
            walk.Tick(DPad.None, tick == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.Chest is { IsOpen: true, BlocksControl: true } && walk.CollectedRoomFlags == 0x20 &&
                walk.Position == expectedPosition, $"opening at update {tick}");
            var chest = walk.Chest!;
            var count = walk.Inventory.GashaSeeds;
            Check(count == (tick == 33 ? awarded : stock) && chest.TextRequested == (tick == 33) &&
                equipped == (walk.Inventory.A, walk.Inventory.B), $"award at update {tick}");
            var display = chest.DisplayPosition.GetValueOrDefault();
            writer.Write(display.Y);
            writer.Write(display.X);
            writer.Write((byte)((count / 10 << 4) | count % 10)); // original count is packed decimal
            writer.Write(chest.TextRequested);
        }

        var expectedTrace = (game, stock) switch
        {
            (Game.Ages, 9) => "c88b52fe06b6b48923316508ab9148c063a69dbefba4de9dd08a96b6c4e2c9f9",
            (Game.Ages, 99) => "d3870fc8c6902e6613d6a898a1c19303641c24976aa6df88d7c2bee0135298ef",
            (Game.Seasons, 9) => "654bac362200617f23fc3b8ed5b124fcb9db8bb18fb34b805b2a15142b7ab56a",
            (Game.Seasons, 99) => "398b650159a947a6a086494b8cd2d4acda5f68697999a17892bc8dd7661dc4b9",
            _ => throw new ArgumentOutOfRangeException(nameof(stock)),
        };
        var actual = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
        Check(expectedTrace == actual, $"native rising sprite and award trace ({actual})");
        if (stock == 9)
        {
            var filePrefix = Path.Combine(directory, game.ToString().ToLowerInvariant());
            using var art = File.OpenRead($"{filePrefix}-treasure-0d.orti");
            Check(TreasureArtwork.Read(art, 0x0d).Any(pixel => pixel != 0), "original Gasha Seed sprite");
            using var text = File.OpenRead($"{filePrefix}-text-044b.ordg");
            var box = NativeTextbox.Read(text, 0x4b);
            box.Open();
            var updates = 0;
            while (box.IsOpen && updates < 500)
            {
                box.Tick(box.AwaitsInput);
                updates++;
            }
            Check(updates == (game == Game.Ages ? 315 : 396), $"original text timing ({updates})");
        }

        walk.Tick(DPad.None, itemTextClosed: true);
        walk.EnableChests(_ => admission);
        walk.Tick(DPad.None, ItemButtons.A);
        Check(walk.Chest is { IsOpen: true, BlocksControl: false } && walk.Inventory.GashaSeeds == awarded, "one-shot reopen");

        void Check(bool success, string field)
        {
            if (!success)
                throw new InvalidDataException($"Native {game} {address} Gasha chest differs: {field}.");
        }
    }
}
