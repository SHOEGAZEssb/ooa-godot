using System.Security.Cryptography;
using Oracle.Core;

internal static class CrackedFloorChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x78), 0x4c,
            "559630d5f3ea79501aa7d5387686e95b3ebddef3477f53f836a6ca247b75cfad",
            "4ecd3a22bd468620cd2410cfe400c3fb180f212728d0e671eb1984824ed1318f");
        Verify(Game.Seasons, new(4, 0x20), 0x19,
            "c9d2331c00cee1da74c6d48d9969a933a6daa28c3fb1a36a418bd3f430dac1a6",
            "b0d2794adb6133be44747054c72c3bee159b173ec653baa6485706b230dca28f");

        void Verify(Game game, LayoutAddress room, byte start, string waitingDigest, string retreatDigest)
        {
            var name = game.ToString().ToLowerInvariant();
            using var tileSelector = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSelector, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var tileProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(tileProps, game, choice).Compose(layout, true);
            using var moving = Open("orwk");
            using var edge = Open("orst");
            using var warp = Open("orwp");
            var walking = GroundWalking.Read(moving, game);
            var edges = OverworldEdges.Read(edge, game);
            var warps = WarpCatalog.Read(warp, game);
            var roomGround = new LogicalRoomGround(room, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            var dry = RoomTileState.CellCenter(start);
            var target = start + 1;
            var original = layout.TileAt(target & 15, target >> 4);
            Check(original == 0x4d && terrain.At(target) == LinkTerrain.CrackedFloor, "original cracked surface changed");

            Replay([(DPad.Right, 15), (DPad.None, 95)], waitingDigest, 39);
            Replay([(DPad.Right, 15), (DPad.None, 12), (DPad.Left, 15), (DPad.None, 20),
                (DPad.Right, 15), (DPad.None, 95)], retreatDigest, 101);

            void Replay((DPad Input, int Updates)[] route, string expected, int collapse)
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, roomGround, dry);
                walk.EnableGroundEffects(initialFacing: 1);
                using var buffer = new MemoryStream();
                using var trace = new BinaryWriter(buffer);
                var tick = 0;
                foreach (var (input, updates) in route)
                for (var index = 0; index < updates; index++, tick++)
                {
                    walk.Tick(input);
                    var cracked = tick >= collapse;
                    Check(walk.MetatileAt(target, original) == (cracked ? 0xf3 : original) &&
                        walk.Collisions[target] == (cracked ? 0x10 : 0), $"wrong tile or collision on update {tick}");
                    var phase = walk.Pit!.Phase;
                    var expectedPhase = (tick - collapse) switch
                    {
                        0 => PitPhase.BeginFall,
                        >= 1 and < 38 => PitPhase.Falling,
                        >= 38 and < 40 => PitPhase.Hidden,
                        >= 40 and < 56 => PitPhase.Recovering,
                        _ => PitPhase.None,
                    };
                    Check(phase == expectedPhase, $"wrong fall phase on update {tick}: {phase}, expected {expectedPhase}");
                    trace.Write(walk.Position.Y);
                    trace.Write(walk.Position.X);
                    trace.Write(walk.MetatileAt(target, original));
                    trace.Write(walk.Collisions[target]);
                    trace.Write((byte)phase);
                    trace.Write((byte)walk.Vitality.Health);
                }

                var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                Check(hash == expected, $"native trace differs: {hash}");
                Check(walk.Position == dry && walk.Vitality.Health == 10, "did not return to the dry entrance");
                Check(terrain.At(target) == LinkTerrain.CrackedFloor && collisions.Tiles[target] == 0, "room definition was mutated");
                for (var index = 0; index < 17 && !walk.Pit!.ControlsLocked; index++)
                    walk.Tick(DPad.Right);
                Check(walk.Pit!.ControlsLocked, "collapsed floor did not behave as an ordinary pit on re-entry");
            }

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
