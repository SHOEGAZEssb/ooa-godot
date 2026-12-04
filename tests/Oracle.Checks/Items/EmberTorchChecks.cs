using System.Security.Cryptography;
using Oracle.Core;

internal static class EmberTorchChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(5, 0xa8), 0x56,
            "f646013c074e2afecd0fc066d336fb23b5d28e688ab43bdf570a635e7b9be173",
            "28e187fe7ae739764fdb09aaf21e1d41ac7e712d62e859abc1676dcf1ec83f6f");
        Verify(Game.Seasons, new(4, 0x61), 0x3c,
            "36b1d4c61c2e3637ecb4e5c7196b7c4ed7bfd1476860cad577548d1a61cbacd1",
            "b51b77652f5b267f5083a79df1ef32209e93a639137d7156ac36baabf7c2cbe7");

        void Verify(Game game, LayoutAddress address, byte torch, string hitDigest, string missDigest)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var catalog = RoomObjectCatalog.Read(objects, game);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                : tilesets.SeasonsRoom(address.Group, address.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propertyBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(propertyBytes, game, choice);
            var (collision, terrain) = properties.Compose(layout, true);
            var entrance = new LogicalRoomGround(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
            using var ruleBytes = Open("oret");
            var rules = EmberSeedRules.Read(ruleBytes, game);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var artBytes = Open("orse", "-ember-satchel");
            var art = EmberSeedArtwork.Read(artBytes, game);
            if (!art.Pose(false).Any(pixel => pixel != 0) || art.Pose(false).SequenceEqual(art.Pose(true)))
                throw new InvalidDataException($"Native {game} seed/flame artwork did not resolve.");
            using var walkingBytes = Open("orwk");
            var walking = GroundWalking.Read(walkingBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            var position = RoomTileState.CellCenter(torch);
            position = position with { Y = (ushort)(position.Y + 0x1000) };

            Run(0, press: true, updates: 8, hitDigest);
            Run(2, press: true, updates: 10, missDigest);
            Run(0, press: false, updates: 10, "3f83342c53b8e4337fa0f8ba2644ed9700caf3af59ec9f2dbf403c46f71718c1");

            void Run(int direction, bool press, int updates, string expected)
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, entrance, position);
                walk.EnableGroundEffects(initialFacing: direction);
                walk.EnableEmberSeeds(rules, motion);
                walk.EnableTorches((_, tiles) =>
                    RoomTorches.Admit(layout, tiles, properties, catalog.Select(address.Group, address.Index)));
                walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
                walk.SetEmberSeeds(2);
                using var buffer = new MemoryStream();
                using var trace = new BinaryWriter(buffer);
                for (var tick = 1; tick <= updates; tick++)
                {
                    walk.Tick(DPad.None, tick == 1 && press ? ItemButtons.B : ItemButtons.None);
                    byte[] cues = !press ? [] : (direction, tick) switch
                    {
                        (0, 8) => [0x72],
                        (2, 9) => [0x52, 0x72],
                        _ => [],
                    };
                    if (!walk.Audio.Effects.SequenceEqual(cues))
                        throw new InvalidDataException($"Native {game} {address} torch cue differs at update {tick}.");
                    var seed = walk.Ember;
                    trace.Write(seed?.State ?? 0);
                    trace.Write(seed?.Position.Y ?? 0);
                    trace.Write(seed?.Position.X ?? 0);
                    trace.Write(seed?.Z ?? 0);
                    trace.Write(walk.ChangedTiles.GetValueOrDefault(torch, (byte)8));
                    trace.Write((byte)walk.LitTorchCount);
                    trace.Write((byte)walk.EmberSeeds);
                }
                var actual = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                if (actual != expected)
                    throw new InvalidDataException($"Native {game} {address} Ember trace differs: aim={direction}, press={press}, {actual}.");
                if (walk.LitTorchCount > 1 || walk.ChangedTiles.Count > 1)
                    throw new InvalidDataException("A single seed lit unrelated torches.");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}
