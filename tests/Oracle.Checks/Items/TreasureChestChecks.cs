using Oracle.Core;
using System.Security.Cryptography;

internal static class TreasureChestChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = entries.PastMakuInterior(8);
        var placement = entries.ChestIn(4, 8) ?? throw new InvalidDataException("Missing native chest.");
        Require(placement is { Tile: 0x57, Treasure: ChestPlacement.SmallKey, Subtype: 3, Text: 0x1a, Graphics: 0x42 } &&
            entries.ChestIn(4, 0x16) is { Tile: 0x17, CanAwardDungeonKey: true }, "Native key chest table differs.");
        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, room);
        var tiles = new RoomTileState(collision);
        var keys = new DungeonKeys();
        var chest = new TreasureChest(tiles, placement, _ => keys.Grant(13));
        var player = new WalkingPosition(0x7800, 0x6200);
        Require(!chest.TryOpen(player, 0, 0xc0, true), "Cannot open a chest that has not appeared.");
        tiles.Replace(placement.Tile, TreasureChest.ClosedMetatile, 15);
        Require(!chest.TryOpen(player, 0, 0xc0, false) && !chest.TryOpen(player, 1, 0x03, true) &&
            !chest.TryOpen(player, 0, 0x40, true) &&
            !chest.TryOpen(player with { X = 0x8800 }, 0, 0xc0, true), "Chest accepted an invalid entry.");
        Require(chest.TryOpen(player, 0, 0xc0, true) && chest.IsOpen && chest.BlocksControl && chest.DisplayPosition is null,
            "Chest missed the original A press or opened at the wrong time.");
        for (var tick = 1; tick <= 33; tick++)
        {
            chest.Tick();
            var position = new WalkingPosition(0x7800, (ushort)(0x5000 - (tick - 1) * 0x40));
            Require(chest.DisplayPosition == position && keys.Count(13) == (tick == 33 ? 1 : 0) &&
                chest.TextRequested == (tick == 33), $"Original chest rise/award differs at {tick}.");
        }
        chest.Tick();
        chest.CloseText();
        Require(!chest.BlocksControl && chest.DisplayPosition is null && keys.Count(13) == 1 && keys.Count(0) == 0 &&
            !chest.TryOpen(player, 0, 0xc0, true), "Chest reopened or granted a second key.");
        chest = new TreasureChest(new RoomTileState(collision), placement, _ => keys.Grant(13));
        chest.RestoreOpenTile();
        Require(chest.IsOpen && !chest.TryOpen(player, 0, 0xc0, true), "Restored chest reopened.");

        using var proofBytes = Open("ages-pressure-chest.orpc");
        var proof = PressureRevealArtwork.Read(proofBytes);
        Require(Hash(proof.ChestRoute) == "1f314305e155232d7c1dcfcb962890f2d82389c6d65412fba46ef9d6657fe64a",
            "The 802 original approach and award updates differ.");
        using var artBytes = Open("ages-small-key.orct");
        var art = ChestArtwork.Read(artBytes);
        Require(Hash(art.OpenTile.Concat(art.Treasure).ToArray()) ==
            "88674a624a70ab9098fbba22cc5872db0a47ebfc2e01deb6e3dbccc1b616798e", "Original chest and key pixels differ.");
        using var textBytes = Open("ages-small-key.ordg");
        var text = NativeTextbox.Read(textBytes, placement.Text);
        using var rgb = new MemoryStream();
        for (var index = 0; index < text.ImageCount; index++)
            rgb.Write(text.RenderRgb(index));
        Require(text.Top == 78 && text.ImageCount == 68 && Hash(rgb.ToArray()) ==
            "c1e42336bc987cf7f23b099a1a29a29bb4ff354378fdac6d5fb16d808b9e8279", "Original small-key textbox pixels differ.");
        text.Open();
        var gates = new List<int>();
        for (var tick = 0; tick < 546; tick++)
        {
            Require(text.IsOpen, $"Key textbox closed early at {tick}.");
            if (text.AwaitsInput)
                gates.Add(tick);
            text.Tick(text.AwaitsInput);
        }
        Require(!text.IsOpen && gates.SequenceEqual([155, 375, 544]), "Native key text input gates differ.");
    }

    internal static void VerifyCatalog(string directory)
    {
        foreach (var (game, count, nativeHash) in new[]
        {
            (Game.Ages, 131, "7b171112cb0e3abc94f2e70f8d516706853b3ea466420e41996ef754d8bcb79f"),
            (Game.Seasons, 108, "4f3111908a308c953945a0973459d83b70e44b5e5bdbd0519d34874335b4e69b"),
        })
        {
            using var pack = File.OpenRead(Path.Combine(directory, $"{game.ToString().ToLowerInvariant()}.orad"));
            var catalog = RoomEntryCatalog.Read(pack, game);
            using var data = new MemoryStream();
            for (byte group = 0; group < 8; group++)
            for (var room = 0; room < 256; room++)
            {
                if (catalog.ChestIn(group, (byte)room) is { } chest)
                    data.Write([(byte)room, group, chest.Tile, chest.Treasure, chest.Subtype, chest.Presentation,
                        chest.Parameter, chest.Text, chest.Graphics]);
            }
            Require(data.Length == count * 9 && Hash(data.ToArray()) == nativeHash,
                $"{game}: imported chest catalog differs from the native lookup or treasure setup.");
            if (game != Game.Seasons)
                continue;
            Require(catalog.ChestIn(0, 0xff) is { Tile: 0x18, Treasure: 0x2d, Parameter: 0x0d },
                "The real room $00ff must not be mistaken for the tile terminator.");
            Require(catalog.ChestIn(2, 0x9b) == catalog.ChestIn(3, 0x9b) && catalog.ChestIn(6, 0) is null,
                "The ROM aliases or empty logical groups did not resolve correctly.");
            Require(catalog.ChestIn(4, 6) is { Tile: 0x27, Treasure: 5, Parameter: 1, Text: 0x1c, Graphics: 0x10 } &&
                catalog.ScriptedChest is { Tile: 0x27, GrantLevel: 1, Text: 0x1c },
                "The scripted sword event must use the shared chest tile and item data.");
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}
