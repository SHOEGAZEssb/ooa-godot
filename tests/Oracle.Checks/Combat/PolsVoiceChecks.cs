using System.Security.Cryptography;
using Oracle.Core;

internal static class PolsVoiceChecks
{
    internal static void Verify(string directory, bool clearRoom = false)
    {
        Verify(Game.Ages, new(4, 0x57), 0x58, clearRoom
            ? "81cb238775caf8829ba05402cb3d4e83ccaf931909bd22936632c08be6525c79"
            : "9ad52bb4671b075afff9bc432a451cc0b707251cd48ef96363bd0a84c70c68a3");
        Verify(Game.Seasons, new(4, 0x59), 0x56, clearRoom
            ? "45aab12835b2b6efe0417c5831123bc2c073cdaca2923763d0161645145eb650"
            : "27212de53df035a0d95677711a0f9ef397f824903e15c56fd678d4dc016ab746");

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
            var records = actors.Select(room.Group, room.Index).ToArray();
            ItemDropRules? itemDrops = null;
            if (clearRoom)
            {
                using var drops = Open("orir");
                itemDrops = ItemDropRules.Read(drops, game);
                walk.EnableItemDropRules(itemDrops, random);
                foreach (var kind in new byte[] { 1, 2, 3 })
                    walk.EnableGroundItemDrop(kind);

                using var roomPack = Open("orad");
                var rooms = RoomEntryCatalog.Read(roomPack, game);
                using var shutterPack = Open("ores");
                var shutters = DungeonShutterRules.Read(shutterPack).In(room, records).ToArray();
                walk.EnableDungeonDoors(_ => new(rooms.KeyDoorsIn(layout).ToArray(), rooms.EntryShuttersIn(layout).ToArray(), shutters));
                Check((walk.EnemyGates is not null) == (game == Game.Ages), "wrong shutter admission");
            }
            walk.EnableEnemiesWithArrival((_, _, _) => RoomEnemyActors.Admit(room, records,
                motion, collisions, random, itemDrops: itemDrops, enablePolsVoice: true), default);
            var group = walk.Enemies ?? throw new InvalidDataException("Pols Voice room wasn't admitted.");
            Check(group.PolsVoices.Count == 2 && group.EnemyCount == 2, "wrong actor count");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 0; tick < (clearRoom ? game == Game.Ages ? 434 : 404 : 160); tick++)
            {
                var moves = !clearRoom ? DPad.None : game == Game.Ages
                    ? (tick >= 404 ? DPad.Up : DPad.None)
                    : (tick is >= 155 and < 179 ? DPad.Down : DPad.None);
                var bombPressed = tick is 0 or 23 || clearRoom && tick is 200 or 223;
                walk.Tick(moves, bombPressed ? ItemButtons.B : ItemButtons.None);
                if (clearRoom)
                {
                    trace.Write(walk.Position.Y);
                    trace.Write(walk.Position.X);
                    trace.Write((byte)walk.Vitality.Health);
                    trace.Write((byte)walk.BombStock);
                    trace.Write((byte)(walk.RoomEnemyCount ?? 255));
                    trace.Write(walk.EnemyGates?.MetatileAt(8) ?? (byte)0);
                    trace.Write(game == Game.Ages ? walk.Collisions[8] : (byte)0);
                    trace.Write(random.State);
                    foreach (var actor in group.PolsVoices)
                        trace.Write((byte)actor.Health);
                    continue;
                }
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
            if (clearRoom)
                Check(walk.RoomEnemyCount == 0 && walk.Vitality.Health == 8 &&
                    (game != Game.Ages || walk.EnemyGates?.AllPassable == true && walk.Position == new WalkingPosition(0x8440, 0x4200)),
                    "wrong post-clear state or approach");
            else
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
