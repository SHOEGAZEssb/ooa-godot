using System.Security.Cryptography;
using Oracle.Core;

internal static class EmberTreeChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(0, 0x78), 0x52, 6, "4b97213340a41db8a332e315421481406f2d923466e7f86fa9ee91b25b6742c2");
        Verify(Game.Seasons, new(0, 0xf8), 0x32, 7, "4c2768ace50467afcb4fcb7e0326e20099190f52c9df660f9f7b2e5107f6e24f");

        void Verify(Game game, LayoutAddress address, byte startY, byte refillIndex, string expectedHash)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var roomTilesets = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(roomTilesets, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                : tilesets.SeasonsRoom(address.Group, address.Index, Season.Winter);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(props, game, choice).Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walkBytes = Open("orwk");
            using var edgesBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var artBytes = Open("orsw", "-link-swing");
            using var motionBytes = Open("orfl");
            using var rulesBytes = Open("orut");
            var movement = GroundWalking.Read(walkBytes, game);
            var edges = OverworldEdges.Read(edgesBytes, game);
            var warps = WarpCatalog.Read(warpBytes, game);
            var sword = LinkSwordArtwork.Read(artBytes, game);
            var motion = ActorMotion.Read(motionBytes, game);
            var rules = SeedTreeRules.Read(rulesBytes, game);
            var mode = game == Game.Ages ? (byte)0 : (byte)Season.Winter;

            var walk = Begin(mode, satchel: true);
            Check(walk.TreeSeeds.Count == 3, "the native placement didn't admit three fruits");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 40; tick++)
            {
                walk.Tick(DPad.None, tick < 4 ? ItemButtons.B : ItemButtons.None);
                trace.Write((byte)walk.EmberSeeds);
                foreach (var seed in walk.TreeSeeds)
                {
                    trace.Write((byte)seed.Phase);
                    trace.Write(seed.Phase == TreeSeedPhase.Gone ? (ushort)0 : seed.Position.Y);
                    trace.Write(seed.Phase == TreeSeedPhase.Gone ? (ushort)0 : seed.Position.X);
                    trace.Write(seed.Phase == TreeSeedPhase.Gone ? (short)0 : seed.Z);
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(hash == expectedHash, $"sword and seed trace differs: {hash}");
            Check(walk.EmberSeeds == 20 && walk.TreeSeeds.All(seed => seed.Phase == TreeSeedPhase.Gone), "stock or remaining fruit differs");

            var unprepared = Begin(mode, satchel: false);
            for (var tick = 1; tick <= 30; tick++)
                unprepared.Tick(DPad.None, tick < 4 ? ItemButtons.B : ItemButtons.None);
            Check(unprepared.TreeSeeds.All(seed => seed.Phase == TreeSeedPhase.Hanging), "seeds fell without a satchel");
            if (game == Game.Seasons)
                Check(Begin((byte)Season.Spring, satchel: true).TreeSeeds.Count == 0, "tree bore Ember Seeds in spring");

            foreach (var distinct in new[] { 1, 7, 8 })
            {
                var growth = new SeedTreeGrowth();
                growth.Exhaust(refillIndex, address);
                for (byte index = 1; index <= distinct; index++)
                {
                    growth.Enter(new(0, index), eligible: true);
                    growth.Enter(new(0, index), eligible: true);
                }
                Check(!growth.IsRipe(refillIndex), "tree regrew before returning");
                growth.Enter(address, eligible: true);
                Check(growth.IsRipe(refillIndex) == (distinct == 8), $"unexpected ripeness after {distinct} rooms");
            }

            LogicalRoomWalk Begin(byte gameMode, bool satchel)
            {
                var play = new LogicalRoomWalk(movement, edges, warps, _ => null, ground,
                    new(0x5000, (ushort)((startY + 6) << 8)));
                play.EnableGroundEffects(initialFacing: 0);
                play.EnableSword(sword, initialFacing: 0);
                play.Inventory.Grant(InventoryItem.Sword, 1);
                if (satchel)
                    play.Inventory.Grant(InventoryItem.SeedSatchel, 1);
                play.SetEmberSeeds(3);
                play.EnableSeedTrees(rules, motion, actors, _ => layout, gameMode);
                for (var tick = 0; tick < 12; tick++)
                    play.Tick(DPad.Up);
                play.Tick(DPad.None);
                Check(play.Position == new WalkingPosition(0x5000, (ushort)(startY << 8)), "could not walk to the verified harvest position");
                return play;
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {address}: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
