using Oracle.Core;
using System.Security.Cryptography;

internal static class RandomStalfosChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        using var rooms = Open("orat");
        var selected = RoomTilesetCatalog.Read(rooms, game).SeasonsRoom(4, 0x19, Season.Spring);
        using var layouts = Open("orly");
        var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
        using var properties = File.OpenRead(Path.Combine(directory, $"seasons-metatiles-{MetatileProperties.Key(selected)}.ormt"));
        var metatiles = MetatileProperties.Read(properties, game, selected);
        var (collision, terrain) = metatiles.Compose(layout, true);
        using var surfaces = Open("orsp");
        var spawnSurfaces = EnemySpawnSurfaces.Read(surfaces, game);
        using var objects = Open("orob");
        var records = RoomObjectCatalog.Read(objects, game).Select(4, 0x19).ToArray();
        var rule = records.Single(record => record.Kind == RoomObjectKind.RandomEnemy);
        using var nativeArt = File.OpenRead(Path.Combine(directory, "seasons-stalfos.orsa"));
        var artwork = StalfosArtwork.Read(nativeArt);
        var artHash = Convert.ToHexString(SHA256.HashData(artwork.Poses.SelectMany(pose => pose).ToArray())).ToLowerInvariant();
        if (artHash != "fc90dc388c5179c2b7c10bc6ef501d3a088e3977df3af7f307abf7bcb1ca78e3" ||
            artwork.Contact != new BodyContact(6, 6, 0xfc, 0x22, 0x0f))
            throw new InvalidDataException("Native Seasons Stalfos artwork or contact was not imported.");
        using var motionPack = Open("orfl");
        var motion = ActorMotion.Read(motionPack, game);
        foreach (var (seed, direction, placementBytes, afterPlacement, digest) in new (ushort, ScreenEdge, string, ushort, string)[]
        {
            (0x715a, ScreenEdge.Up, "014888022818036848042838", 0x745f, "cb3501c96324c19b97d0c942cd99c11c5b2fa343edbd2cc0b52cd468aa9e9944"),
            (0x99b3, ScreenEdge.Right, "0158b80268c80328980438c8", 0x136b, "e7970223e71cab9ad02737442e78001d61f9a5886b3a856e3233f2bb29c87119"),
            (0xc27e, ScreenEdge.Left, "0128980278780378a8042888", 0xd295, "7e404226e0a134d37177c970d69e0adc54505ba29d775cfb3f4f3570f37f8748"),
        })
        {
            var random = new OracleRandom(seed);
            var positions = new RandomEnemyPlacement(random).PlaceGroupWithSlots(new(0x19, rule.Flags, rule.Id, rule.Subtype),
                direction, large: true, tile => spawnSurfaces.CanSpawn(selected.CollisionIndex, layout.TileAt(tile & 15, tile >> 4), collision.Tiles[tile]));
            var actual = Convert.ToHexString(positions.SelectMany(spawn =>
                new[] { spawn.Slot, (byte)(spawn.Position.Y >> 8), (byte)(spawn.Position.X >> 8) }).ToArray()).ToLowerInvariant();
            if (actual != placementBytes || random.State != afterPlacement)
                throw new InvalidDataException($"Native Stalfos admission differs at seed ${seed:x4}: {actual}, RNG {random.State:x4}.");
            random = new OracleRandom(seed);
            var encounter = Admit(random, direction);
            var actors = encounter.Stalfos?.Actors ?? throw new InvalidDataException("The shared runner did not admit Stalfos.");
            if (!actors.Select(actor => actor.Position).SequenceEqual(positions.Select(spawn => spawn.Position)))
                throw new InvalidDataException("The shared runner changed the native placement order.");
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 96; tick++)
            {
                encounter.Tick(tick, new(0x7800, 0xa600));
                writer.Write(random.State);
                foreach (var actor in actors)
                {
                    writer.Write(actor.Position.Y);
                    writer.Write(actor.Position.X);
                    writer.Write(new[] { actor.State, actor.Timer, actor.Angle, artwork.Contact.RadiusY, artwork.Contact.RadiusX, artwork.Contact.Damage, (byte)actor.Health });
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != digest)
                throw new InvalidDataException($"Native Stalfos updates differ at seed ${seed:x4}: {hash}.");
        }

        // Run the real room tick loop and clear the imported encounter with
        // exact sword hitboxes. This is a fixed combat fixture, not user input.
        using var walking = Open("orwk");
        using var edges = Open("orst");
        using var warps = Open("orwp");
        using var scripts = Open("orsc");
        var dungeonScripts = DungeonScriptCatalog.Read(scripts, game);
        var address = new LayoutAddress(4, 0x19);
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
        var play = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game), WarpCatalog.Read(warps, game),
            _ => null, ground, new(0x7800, 0xa600));
        var rng = new OracleRandom(0x715a);
        play.EnableEnemies((_, direction, defeated) => Admit(rng, direction!.Value, defeated), default, ScreenEdge.Up);
        play.EnableRewards((_, tiles) => new(dungeonScripts, records, tiles, metatiles));
        var group = play.Enemies?.Stalfos ?? throw new InvalidDataException("The walk did not admit the native room actors.");
        var producer = dungeonScripts.Admit(records).Single();
        play.Tick(DPad.None);
        if (play.ChangedTiles.Count != 0 || play.Enemies!.EnemyCount != 4)
            throw new InvalidDataException("The native chest must start hidden behind all four Stalfos.");
        foreach (var actor in group.Actors)
        {
            var blade = new SwordBlade(actor.Position, 0, 0, 2);
            if (!play.Enemies.TrySword(blade, play.Position, default))
                throw new InvalidDataException("The fixture sword hit did not reach a Stalfos.");
        }
        var cleared = -1;
        var reveal = -1;
        var cueKinds = new List<RoomSceneEffect>();
        for (var tick = 0; tick < 100; tick++)
        {
            play.Tick(DPad.None);
            if (cleared < 0 && play.Enemies.EnemyCount == 0)
                cleared = tick;
            if (reveal < 0 && play.ChangedTiles.TryGetValue(producer.Tile, out var tile) && tile == TreasureChest.ClosedMetatile)
                reveal = tick;
            cueKinds.AddRange(play.RewardCues.Select(cue => cue.Effect));
            if (cleared < 0 && (play.RewardCues.Count != 0 || play.ChangedTiles.Count != 0))
                throw new InvalidDataException("The room rewarded Link before the last defeat part finished.");
        }
        if (cleared < 0 || reveal - cleared != 33 || play.ChangedTiles.Count != 1 ||
            !cueKinds.SequenceEqual(new[] { RoomSceneEffect.PlaySound, RoomSceneEffect.SpawnPuff }))
            throw new InvalidDataException($"The common reward did not reveal exactly once after combat: clear {cleared}, reveal {reveal}, cues {string.Join(",", cueKinds)}.");

        RoomEnemyActors Admit(OracleRandom rng, ScreenEdge direction, byte defeated = 0)
            => RoomEnemyActors.Admit(new(4, 0x19), records, motion, collision, rng, direction, defeated,
                tile => spawnSurfaces.CanSpawn(selected.CollisionIndex, layout.TileAt(tile & 15, tile >> 4), collision.Tiles[tile]),
                artwork.Contact);
        Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, "seasons." + suffix));
    }
}
