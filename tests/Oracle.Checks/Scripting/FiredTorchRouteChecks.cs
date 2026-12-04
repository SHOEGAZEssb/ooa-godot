using Oracle.Core;

internal static class FiredTorchRouteChecks
{
    internal static void Verify(string directory, byte? gashaStock = null)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 0x55);
        using var entryBytes = Open("orad");
        var entries = RoomEntryCatalog.Read(entryBytes, game);
        using var tileBytes = Open("orat");
        var choice = RoomTilesetCatalog.Read(tileBytes, game).AgesRoom(address.Group, address.Index);
        using var layoutBytes = Open("orly");
        var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
        using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
        var properties = MetatileProperties.Read(metatileBytes, game, choice);
        var (collision, terrain) = properties.Compose(layout, true);
        using var objects = Open("orob");
        var records = RoomObjectCatalog.Read(objects, game).Select(address.Group, address.Index).ToArray();
        using var scripts = Open("orsc");
        var scriptCatalog = DungeonScriptCatalog.Read(scripts, game);
        using var walking = Open("orwk");
        using var edges = Open("orst");
        using var warps = Open("orwp");
        var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
        var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
            WarpCatalog.Read(warps, game), _ => null, ground, RoomTileState.CellCenter(0x7c));
        walk.EnableGroundEffects(initialFacing: 3);
        walk.EnableTorches((_, tiles) => RoomTorches.Admit(layout, tiles, properties, records));
        walk.EnableRewards((_, tiles) => new(scriptCatalog, records, tiles, properties, choice.DungeonIndex));
        walk.EnableFloorBlocks(_ => new(entries.FloorBlocksIn(layout).ToArray()));
        using var ember = Open("oret");
        using var motion = Open("orfl");
        walk.EnableEmberSeeds(EmberSeedRules.Read(ember, game), ActorMotion.Read(motion, game));
        using var ranged = Open("orer");
        walk.EnableRangedSeeds(RangedEmberRules.Read(ranged, game), _ => new(layout, choice.CollisionIndex));
        walk.Inventory.Grant(walk.RangedSeedLauncher, 1);
        walk.SetEmberSeeds(5);

        var route = new (byte Keys, int Frames)[]
        {
            (0x20,28), (0,45), (0x10,6), (0x80,16),
            (0x20,28), (0,45), (0x10,6), (0x80,16),
            (0x20,28), (0,45), (0x10,6), (0x62,3),
            (0,80), (0x40,32), (0x20,16), (0x40,4), (0xa2,3), (0,99),
        };
        var tick = 0;
        foreach (var (keys, frames) in route)
        for (var i = 0; i < frames; i++, tick++)
        {
            walk.Tick((DPad)(keys & 0xf0), (ItemButtons)(keys & 3));
            Check(walk.ChangedTiles.ContainsKey(0x7b) == (tick >= 24) &&
                walk.ChangedTiles.ContainsKey(0x8b) == (tick >= 119) &&
                walk.ChangedTiles.ContainsKey(0x9b) == (tick >= 214), "block pushes");
            Check(walk.ChangedTiles.ContainsKey(0x98) == (tick >= 301) &&
                walk.ChangedTiles.ContainsKey(0x96) == (tick >= 443), "ricochets and torch order");
            Check(walk.ChangedTiles.ContainsKey(0x4c) == (tick >= 461), "chest appearance");
            Check(walk.EmberSeeds == (tick < 272 ? 5 : tick < 407 ? 4 : 3), "Ember stock");
            Check(walk.Vitality.Health == 12, "walkable route");
        }

        if (gashaStock is byte stock)
        {
            var placement = entries.ChestIn(address.Group, address.Index)
                ?? throw new InvalidDataException("Ages Grotto Gasha chest was not imported.");
            GashaChestChecks.VerifyAward(directory, game, walk, new(placement, 0xa3, choice.DungeonIndex),
                stock, expectedPosition: new(200 << 8, 82 << 8), (DPad.Right, 16), (DPad.Up, 42));
        }

        void Check(bool success, string field)
        {
            if (!success)
                throw new InvalidDataException($"Native Ages Grotto {field} differ on update {tick}.");
        }

        Stream Open(string extension, string infix = "")
            => File.OpenRead(Path.Combine(directory, "ages" + infix + "." + extension));
    }
}
