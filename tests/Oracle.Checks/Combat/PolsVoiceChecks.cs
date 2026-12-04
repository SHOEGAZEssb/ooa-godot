using System.Security.Cryptography;
using Oracle.Core;

internal static class PolsVoiceChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x57), 0x58, "9ad52bb4671b075afff9bc432a451cc0b707251cd48ef96363bd0a84c70c68a3");
        Verify(Game.Seasons, new(4, 0x59), 0x56, "27212de53df035a0d95677711a0f9ef397f824903e15c56fd678d4dc016ab746");

        void Verify(Game game, LayoutAddress room, byte start, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var tileSelector = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSelector, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var tileProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(tileProps, game, choice);
            var (collisions, terrain) = properties.Compose(layout, true);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var artBytes = Open("orpv", "-pols-voice");
            var art = PolsVoiceArtwork.Read(artBytes, game);
            Check(art.Length == 2 && art.All(pose => pose.Any(value => value != 0)), "missing native poses");
            using var moving = Open("orwk");
            using var edge = Open("orst");
            using var warp = Open("orwp");
            using var tileRules = Open("orbk");
            using var bombRules = Open("orbu");
            var random = new OracleRandom(0x5070);
            var walk = new LogicalRoomWalk(GroundWalking.Read(moving, game), OverworldEdges.Read(edge, game),
                WarpCatalog.Read(warp, game), _ => null, new(room, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex },
                RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableBombs(OracleBombRules.Read(bombRules, game), BreakableTiles.Read(tileRules, game),
                _ => new(layout, choice.CollisionIndex, properties));
            walk.Inventory.Grant(InventoryItem.Bomb, 1);
            walk.SetBombStock(3);
            walk.EnableEnemiesWithArrival((_, _, _) => RoomEnemyActors.Admit(room, actors.Select(room.Group, room.Index),
                motion, collisions, random, enablePolsVoice: true), default);
            var group = walk.Enemies ?? throw new InvalidDataException("Pols Voice room wasn't admitted.");
            Check(group.PolsVoices.Count == 2 && group.EnemyCount == 2, "wrong actor count");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 0; tick < 160; tick++)
            {
                walk.Tick(DPad.None, tick is 0 or 23 ? ItemButtons.B : ItemButtons.None);
                if (tick == 151)
                    Check(group.PolsVoices[0].Defeat.Age == 0 && group.EnemyCount == 2, "wrong defeat puff handoff");
                if (tick >= 135)
                    continue;
                trace.Write(walk.Position.Y);
                trace.Write(walk.Position.X);
                trace.Write((byte)walk.Vitality.Health);
                trace.Write(walk.Bomb?.Blast?.Radius ?? (byte)0);
                trace.Write(random.State);
                foreach (var actor in group.PolsVoices)
                {
                    trace.Write(actor.State);
                    trace.Write(actor.Timer);
                    trace.Write(actor.Angle);
                    trace.Write(actor.Position.Y);
                    trace.Write(actor.Position.X);
                    trace.Write(actor.Z);
                    trace.Write(actor.VerticalSpeed);
                    trace.Write((byte)actor.Health);
                }
            }

            var actual = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(actual == expected, $"native Pols Voice trace differs: {actual}");
            Check(group.PolsVoices[0].Health == 0 && group.PolsVoices[1].Health == 3 && walk.Vitality.Health == 10,
                "wrong bomb targets");

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));

            void Check(bool success, string reason)
            {
                if (!success)
                    throw new InvalidDataException($"{game} room {room}: {reason}.");
            }
        }
    }
}
