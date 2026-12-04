using System.Security.Cryptography;
using Oracle.Core;

internal static class MinecartChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x78, 4, 0x87, 0x97, DPad.Up, 83, "60d3c4ff29e6f7b8e89bbcac5e9aa168d8abf6fa6847dd1dcec1c104643017e6");
        Verify(Game.Seasons, 0x15, 1, 0x27, 0x28, DPad.Left, 67, "bae0265a282a62c7e50f72a1f0769c9bb2589d53bad4f72cb91dba14b3634ecd");

        void Verify(Game game, byte index, byte dungeon, byte center, byte start, DPad direction, int updates, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(4, index) : tilesets.SeasonsRoom(4, index, Season.Spring);
            using var loadBytes = Open("orlr");
            var roomRules = RoomLoadRules.Read(loadBytes, game);
            var activeRules = roomRules.ActiveMask(address, _ => 0, _ => false);
            choice = roomRules.Select(address, choice, activeRules, false);
            using var layoutBytes = Open("orly");
            var layout = roomRules.Apply(LayoutPack.Read(layoutBytes, game).Get(choice.Layout), activeRules);
            using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(props, game, choice).Compose(layout, true);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            using var walkBytes = Open("orwk");
            using var edgesBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var motionBytes = Open("orfl");
            using var placementBytes = Open("orsd");
            using var ruleBytes = Open("ormc");
            var placements = DungeonStaticObjects.Read(placementBytes, game);
            var rules = MinecartRules.Read(ruleBytes, game);
            if (choice.DungeonIndex != dungeon)
                throw new InvalidDataException($"{game} {address} must select original dungeon {dungeon}.");

            var walking = GroundWalking.Read(walkBytes, game);
            var edges = OverworldEdges.Read(edgesBytes, game);
            var warps = WarpCatalog.Read(warpBytes, game);
            var walker = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
            walker.EnableGroundEffects(initialFacing: direction == DPad.Up ? 0 : 3);
            walker.EnableMinecarts(placements, rules, ActorMotion.Read(motionBytes, game), _ => layout);
            if (walker.Minecarts.Count != 1 || walker.Minecarts[0].Position != RoomTileState.CellCenter(center))
                throw new InvalidDataException($"{game} {address} must admit the original static cart slot.");

            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            for (var tick = 1; tick <= updates; tick++)
            {
                walker.Tick(direction);
                var cart = walker.Minecarts[0];
                var stage = (byte)cart.Phase;
                if (stage != (tick < 8 ? 0 : tick < 34 ? 1 : tick == 34 ? 2 : 3))
                    throw new InvalidDataException($"{game} {address} native mount stage differs on tick {tick}: {stage} {walker.Position} z={cart.RiderElevation:x4}.");
                writer.Write(stage);
                writer.Write(walker.Position.Y);
                writer.Write(walker.Position.X);
                writer.Write(cart.RiderElevation);
                writer.Write((byte)cart.Direction);
                writer.Write(cart.Position.Y);
                writer.Write(cart.Position.X);
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"{game} {address} minecart trace differs: {hash}.");

            if (game == Game.Ages)
            {
                walker = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                walker.EnableGroundEffects(initialFacing: 0);
                using var freshMotion = Open("orfl");
                var motion = ActorMotion.Read(freshMotion, game);
                walker.EnableMinecarts(placements, rules, motion, _ => layout);
                using var ember = Open("oret");
                using var ranged = Open("orer");
                walker.EnableEmberSeeds(EmberSeedRules.Read(ember, game), motion);
                walker.EnableRangedSeeds(RangedEmberRules.Read(ranged, game), _ => new(layout, choice.CollisionIndex));
                walker.Inventory.Grant(walker.RangedSeedLauncher, 1);
                walker.SetEmberSeeds(5);
                for (var tick = 1; tick <= 57; tick++)
                {
                    var aim = tick is >= 40 and <= 42;
                    walker.Tick(tick <= 34 ? direction : aim ? DPad.Right : DPad.None,
                        aim ? ItemButtons.B : ItemButtons.None);
                    if (tick >= 35 && (walker.ActiveMinecart is not { Direction: 3, Phase: MinecartPhase.Riding } ||
                        walker.Position != new WalkingPosition((ushort)((155 - tick) << 8), 136 << 8)) ||
                        walker.EmberSeeds != (tick < 43 ? 5 : 4) ||
                        (tick >= 43 ? walker.RangedSeed is not { Angle: 8 } seed ||
                            seed.Position != new WalkingPosition((ushort)((125 + (tick - 43) * 3) << 8), 133 << 8)
                            : walker.RangedSeed is not null))
                        throw new InvalidDataException($"Native Ages minecart Seed Shooter differs at update {tick}.");
                }
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}
