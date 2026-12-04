using System.Security.Cryptography;
using Oracle.Core;

internal static class IceMovementChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x90, 0x52, [
            "5e1ba76faa26c1456f5df14407245e2622cfcf1b1a3f703061e38df62d8ac264",
            "4daa9b2505d29f74969a5719c801be441f438d17a287f4b95b32589b57f12760",
        ]);
        Verify(Game.Seasons, 0x78, 0x23, [
            "a6abcc09ab77913aad474c2140a85d8d7a6504be274561d6b8b15db3a35be492",
            "5b669f6ad668a546f2e7749f7a21d05fabb414af5d31750f49e60e15c9159765",
        ]);

        void Verify(Game game, byte index, byte start, string[] expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var room = new LayoutAddress(5, index);
            using var tileSelector = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSelector, game);
            var selected = game == Game.Ages ? tilesets.AgesRoom(room.Group, index) : tilesets.SeasonsRoom(room.Group, index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
            using var tileProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(selected)}");
            var (collisions, terrain) = MetatileProperties.Read(tileProps, game, selected).Compose(layout, true);
            using var motion = Open("oric");
            using var moving = Open("orwk");
            using var edge = Open("orst");
            using var warp = Open("orwp");
            var walking = GroundWalking.Read(moving, game);
            var edges = OverworldEdges.Read(edge, game);
            var warps = WarpCatalog.Read(warp, game);
            var ice = IceMotion.Read(motion, game);

            (DPad Button, int Count)[][] routes = [
                [(DPad.Right, 19), (DPad.None, 18), (DPad.Left, 18), (DPad.None, 30), (DPad.Up, 30), (DPad.None, 30)],
                [(DPad.Right, 19), (DPad.Right | DPad.Down, 24), (DPad.Down, 40), (DPad.None, 28), (DPad.Up, 28)],
            ];
            for (var route = 0; route < routes.Length; route++)
            {
                var spawn = RoomTileState.CellCenter(start);
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null,
                    new(room, selected.Tileset, collisions, terrain) { DungeonIndex = selected.DungeonIndex }, spawn);
                walk.EnableGroundEffects(initialFacing: 1);
                walk.EnableIceMotion(ice);
                using var buffer = new MemoryStream();
                using var trace = new BinaryWriter(buffer);
                var coasting = false;
                foreach (var (buttons, count) in routes[route])
                for (var tick = 0; tick < count; tick++)
                {
                    var before = walk.Position;
                    walk.Tick(buttons);
                    coasting |= walk.OnIce && buttons == DPad.None && before != walk.Position;
                    trace.Write(walk.Position.X);
                    trace.Write(walk.Position.Y);
                    trace.Write(walk.IceMotionAngle);
                    trace.Write((byte)walk.Facing);
                    trace.Write(walk.IceSpeed);
                    trace.Write(walk.AdjacentWalls);
                    trace.Write(walk.OnIce);
                }
                var actual = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                if (actual != expected[route] || (route == 0 && !coasting))
                    throw new InvalidDataException($"{game} ice route {route + 1} differs from the native trace: {actual}.");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
