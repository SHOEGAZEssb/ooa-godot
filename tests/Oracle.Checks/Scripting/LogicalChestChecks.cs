using Oracle.Core;
using System.Security.Cryptography;

internal static class LogicalChestChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        var address = new LayoutAddress(4, 0x19);
        using var entryBytes = Open("seasons.orad");
        var entry = RoomEntryCatalog.Read(entryBytes, game);
        var chest = entry.ChestIn(address.Group, address.Index) ??
            throw new InvalidDataException("The native chamber has no imported chest.");
        Require(chest is { Tile: 0x57, Treasure: ChestPlacement.DungeonMap, Subtype: 0x02, SpawnMode: 6, TextId: 0x0418, Graphics: 0x40 },
            "Native dungeon-map chest descriptor changed.");

        using var tilesets = Open("seasons.orat");
        var choice = RoomTilesetCatalog.Read(tilesets, game).SeasonsRoom(address.Group, address.Index, Season.Spring);
        Require(choice.DungeonIndex == 1, "The native dungeon association changed.");
        using var layouts = Open("seasons.orly");
        var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
        var initialTile = layout.TileAt(chest.Tile & 15, chest.Tile >> 4);
        Require(initialTile is not TreasureChest.ClosedMetatile and not TreasureChest.OpenMetatile,
            "The original reward must start hidden in this chamber.");
        using var properties = Open($"seasons-metatiles-{MetatileProperties.Key(choice)}.ormt");
        var metatiles = MetatileProperties.Read(properties, game, choice);
        var (collision, terrain) = metatiles.Compose(layout, largeLogicalGroup: true);
        using var walkBytes = Open("seasons.orwk");
        using var edgeBytes = Open("seasons.orst");
        using var warpBytes = Open("seasons.orwp");
        using var objectBytes = Open("seasons.orob");
        using var scriptBytes = Open("seasons.orsc");
        using var motionBytes = Open("seasons.orfl");
        using var surfaceBytes = Open("seasons.orsp");
        var surfaces = EnemySpawnSurfaces.Read(surfaceBytes, game);
        using var stalfosArt = Open("seasons-stalfos.orsa");
        var body = StalfosArtwork.Read(stalfosArt).Contact;
        var motion = ActorMotion.Read(motionBytes, game);
        var records = RoomObjectCatalog.Read(objectBytes, game).Select(address.Group, address.Index).ToArray();
        var scripts = DungeonScriptCatalog.Read(scriptBytes, game);
        var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain);
        var start = new WalkingPosition(0x7800, 0x6200);
        var runner = new LogicalRoomWalk(GroundWalking.Read(walkBytes, game), OverworldEdges.Read(edgeBytes, game), WarpCatalog.Read(warpBytes, game),
            _ => null, ground, start);
        runner.EnableEnemies((_, direction, _) => RoomEnemyActors.Admit(address, records, motion, collision,
            new OracleRandom(0x715a), direction, defeated: 0x1e,
            tileAllowed: tile => surfaces.CanSpawn(choice.CollisionIndex, layout.TileAt(tile & 15, tile >> 4), collision.Tiles[tile]),
            stalfosBody: body),
            default, ScreenEdge.Up);
        Require(runner.Enemies?.EnemyCount == 0, "The defeated fixture loaded an enemy.");
        runner.EnableRewards((_, tiles) => new(scripts, records, tiles, metatiles));
        runner.EnableChests(FindChest);
        runner.Tick(DPad.None, ItemButtons.A);
        Require(runner.Chest?.IsOpen == false && runner.CollectedRoomFlags == 0, "Link opened the hidden chest.");
        for (var tick = 0; tick < 50; tick++)
            runner.Tick(DPad.None);
        Require(runner.ChangedTiles.TryGetValue(chest.Tile, out var closed) && closed == TreasureChest.ClosedMetatile, "The known clear did not reveal the chest.");

        runner.Tick(DPad.Up);
        runner.Tick(DPad.None, ItemButtons.A);
        Require(runner.ChangedTiles[chest.Tile] == TreasureChest.OpenMetatile && runner.CollectedRoomFlags == 0x20 &&
            runner.Chest is { BlocksControl: true, TextRequested: false }, "Native opening did not immediately set tile, flag and lock.");
        for (var tick = 1; tick < 16; tick++)
        {
            Require(!runner.DungeonItems.HasMap(1) && !runner.Chest!.TextRequested, "The map was given before native update 16.");
            runner.Tick(DPad.Right);
            Require(runner.Position == start, "The cutscene allowed movement.");
        }
        Require(runner.DungeonItems.HasMap(1) && !runner.DungeonItems.HasMap(0) && runner.Chest is { TextRequested: true } &&
            runner.Chest.DisplayPosition == new WalkingPosition(0x7800, 0x5400), "Native award, text, or held treasure position did not match.");

        using var mapArt = Open("seasons-treasure-40.orti");
        Require(Convert.ToHexString(SHA256.HashData(TreasureArtwork.Read(mapArt, chest.Graphics))).ToLowerInvariant() ==
            "9c22ca16852333f85021dc033e8b699c8620d86d9c629df73af530db07d23149", "Original map object art changed.");
        using var heldPose = Open("seasons-link-hold-two-hands.orlp");
        Require(Convert.ToHexString(SHA256.HashData(HeldItemPose.Read(heldPose))).ToLowerInvariant() ==
            "485fd6f7a9ef2834360867d24d763ade5182d2b9b2a2b0045f1f0fa375f16b51", "Original Link hold pose changed.");
        using var textArt = Open("seasons-text-0418.ordg");
        var text = NativeTextbox.Read(textArt, chest.Text);
        text.Open();
        var updates = 0;
        while (text.IsOpen && updates < 1000)
        {
            text.Tick(text.AwaitsInput);
            updates++;
        }
        Require(updates == 695, $"Native four-page map text did not finish in its recorded duration: {updates}.");
        runner.Tick(DPad.None, itemTextClosed: true);
        Require(runner.Chest is { BlocksControl: false, TextRequested: false }, "Text closure did not release chest control.");
        runner.EnableChests(FindChest);
        runner.Tick(DPad.None, ItemButtons.A);
        Require(runner.Chest is { IsOpen: true, BlocksControl: false } && runner.CollectedRoomFlags == 0x20,
            "Re-admitting an acquired chest did not restore the open tile or allowed a second reward.");

        var progress = new RoomProgress();
        var aliasedRoom = new LayoutAddress(5, address.Index);
        progress.Merge(address, GroundTreasure.ItemObtained);
        Require(progress.FlagsAt(address) == 0x20 && progress.ChestFlags(address) == 0 &&
            !progress.AdmitChest(address, new RoomTileState(collision), chest, _ => throw new InvalidOperationException(), initialTile).IsOpen,
            "An unrelated native pickup bit incorrectly opened a chest.");
        progress.OpenedChest(address);
        progress.Merge(address, 0x80);
        Require(progress.FlagsAt(address) == 0xa0 && progress.FlagsAt(aliasedRoom) == 0 &&
            progress.AdmitChest(address, new RoomTileState(collision), chest, _ => throw new InvalidOperationException(), initialTile)
                is { IsOpen: true, BlocksControl: false } &&
            !progress.AdmitChest(aliasedRoom, new RoomTileState(collision), chest, _ => throw new InvalidOperationException(), initialTile).IsOpen,
            "Shared persistent room effects were lost or leaked into another logical group.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        RoomChestAdmission? FindChest(LogicalRoomGround _) => new(chest, initialTile, choice.DungeonIndex);
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
