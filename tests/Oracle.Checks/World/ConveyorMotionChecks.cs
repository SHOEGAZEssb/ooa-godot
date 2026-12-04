using System.Security.Cryptography;
using Oracle.Core;

internal static class ConveyorMotionChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x56), 0x75,
            [(DPad.Down, 8), (DPad.None, 28), (DPad.Right, 18), (DPad.None, 12)],
            "3d178eabfd126554e1e1f2e9d35938cb1581fd9d176142c18a1dabd2155caeb3", 40);
        Verify(Game.Seasons, new(4, 0x50), 0x46,
            [(DPad.Up, 16), (DPad.None, 22), (DPad.Right, 22), (DPad.None, 12)],
            "3a8ac9da7ae59ae0afe2e1b8de52dfeb877d83cf75d6d5bef8315ce5473bce23", 22);

        void Verify(Game game, LayoutAddress room, byte start, (DPad Input, int Updates)[] route, string expected, int expectedIdleCarries)
        {
            var name = game.ToString().ToLowerInvariant();
            using var tileSelector = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSelector, game);
            var selected = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
            using var tileProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(selected)}");
            var (collisions, terrain) = MetatileProperties.Read(tileProps, game, selected).Compose(layout, true);
            using var moving = Open("orwk");
            using var edge = Open("orst");
            using var warp = Open("orwp");
            var walk = new LogicalRoomWalk(GroundWalking.Read(moving, game), OverworldEdges.Read(edge, game),
                WarpCatalog.Read(warp, game), _ => null, new(room, selected.Tileset, collisions, terrain) { DungeonIndex = selected.DungeonIndex },
                RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 1);

            using var bytes = new MemoryStream();
            using var trace = new BinaryWriter(bytes);
            var idleCarries = 0;
            foreach (var (input, updates) in route)
            for (var tick = 0; tick < updates; tick++)
            {
                walk.Tick(input);
                if (input == DPad.None && walk.ConveyorMoved)
                    idleCarries++;
                trace.Write(walk.Position.X);
                trace.Write(walk.Position.Y);
                trace.Write(walk.PoseAngle);
                trace.Write((byte)walk.Facing);
                trace.Write(walk.AdjacentWalls);
                trace.Write(walk.ConveyorSurface);
            }
            var actual = Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
            if (actual != expected || idleCarries != expectedIdleCarries)
                throw new InvalidDataException($"{game} room {room} conveyor changed: {actual}, {idleCarries} neutral carries.");

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
