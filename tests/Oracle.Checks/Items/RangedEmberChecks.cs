using System.Security.Cryptography;
using Oracle.Core;

internal static class RangedEmberChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(5, 0xa8), 0x56, 4,
            (0, 10, "6c1a44a8574b52be42fac6c29bb2c913d59d4190503725c4f5ff69e43e38c290"),
            (16, 37, "62b029a7a7da15d248d2096467b92a90e3cc5c29e5b66d2ff7fc1a1bde8946ed"));
        Verify(Game.Seasons, new(4, 0x64), 0x34, 1,
            (8, 15, "5f6c343345e548a29e7a4ba8441846dff58ec478471ff665a78c2b2dedfcd52f"),
            (24, 64, "abf7ff90ec7ab63472e67606b090046c15af71c64a9494204172cd3e6b5d39af"));

        void Verify(Game game, LayoutAddress address, byte torch, int spawn, params (int Angle, int Updates, string Digest)[] cases)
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
            var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
            using var walkingBytes = Open("orwk");
            var walking = GroundWalking.Read(walkingBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            var room = new RoomMetatileMap(layout, choice.CollisionIndex);
            using var ruleBytes = Open("orer");
            var rules = RangedEmberRules.Read(ruleBytes, game);
            using var emberBytes = Open("oret");
            var ember = EmberSeedRules.Read(emberBytes, game);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            var origin = RoomTileState.CellCenter(torch);
            origin = game == Game.Ages ? origin with { Y = (ushort)(origin.Y + 0x2000) }
                : origin with { X = (ushort)(origin.X - 0x2000) };

            foreach (var (angle, updates, expected) in cases)
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, origin);
                walk.EnableGroundEffects(initialFacing: angle / 8);
                walk.EnableEmberSeeds(ember, motion);
                walk.EnableTorches((_, tiles) => RoomTorches.Admit(layout, tiles, properties, catalog.Select(address.Group, address.Index)));
                walk.EnableRangedSeeds(rules, _ => room);
                walk.Inventory.Grant(walk.RangedSeedLauncher, 1);
                walk.SetEmberSeeds(2);
                using var buffer = new MemoryStream();
                using var trace = new BinaryWriter(buffer);
                for (var tick = 1; tick <= updates; tick++)
                {
                    walk.Tick(DPad.None, tick <= 3 ? ItemButtons.B : ItemButtons.None);
                    if (walk.AimingRangedSeed != (tick < spawn) || walk.EmberSeeds != (tick < spawn ? 2 : 1))
                        throw new InvalidDataException($"Native {game} {address} ranged item activation differs on tick {tick}.");
                    var flame = (game, angle, tick) is (Game.Ages, 0, 9) or (Game.Ages, 16, 36)
                        or (Game.Seasons, 8, 9) or (Game.Seasons, 24, 4);
                    if (walk.Audio.Effects.Contains((byte)0x72) != flame)
                        throw new InvalidDataException($"Native {game} {address} ranged Ember flame cue differs on tick {tick}.");
                    var seed = walk.RangedSeed;
                    trace.Write(seed?.State ?? 0);
                    trace.Write((byte)(seed?.Angle ?? 0));
                    trace.Write(seed?.Position.Y ?? 0);
                    trace.Write(seed?.Position.X ?? 0);
                    trace.Write(seed?.Z ?? 0);
                    trace.Write(walk.ChangedTiles.GetValueOrDefault(torch, (byte)8));
                    trace.Write((byte)walk.LitTorchCount);
                }
                var actual = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                if (actual != expected)
                    throw new InvalidDataException($"Native {game} {address} ranged Ember trace differs at angle {angle}: {actual}.");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}
