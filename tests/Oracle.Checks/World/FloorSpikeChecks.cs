using System.Security.Cryptography;
using Oracle.Core;

internal static class FloorSpikeChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x9a), 0x48, "1d2187a8873d0c3ce416ea9115939ec40f623c12a1aa48ec87c1c933aebd50c3");
        Verify(Game.Seasons, new(4, 0x29), 0x44, "332f796186a487e9adc2f56b49ce40ba06fae957020219fdec18872cab0d9c33");

        void Verify(Game game, LayoutAddress room, byte start, string expected)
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
            var walk = new LogicalRoomWalk(GroundWalking.Read(moving, game), OverworldEdges.Read(edge, game),
                WarpCatalog.Read(warp, game), _ => null, new(room, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex },
                RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 1);

            (DPad Input, int Updates)[] route = [(DPad.Right, 13), (DPad.None, 18), (DPad.Right, 16),
                (DPad.Left, 8), (DPad.None, 8), (DPad.Right, 16), (DPad.None, 21)];
            var hits = new List<(int Tick, int Health, int Protection, byte Angle, int Recoil)>();
            var tick = 0;
            using var bytes = new MemoryStream();
            using var trace = new BinaryWriter(bytes);
            foreach (var (input, updates) in route)
            for (var index = 0; index < updates; index++, tick++)
            {
                var oldHealth = walk.Vitality.Health;
                walk.Tick(input);
                var vitality = walk.Vitality;
                if (oldHealth != vitality.Health)
                    hits.Add((tick, vitality.Health, vitality.Invulnerability, vitality.KnockbackAngle, vitality.Knockback));
                trace.Write(walk.Position.Y);
                trace.Write(walk.Position.X);
                trace.Write((byte)vitality.Health);
                trace.Write((byte)vitality.Invulnerability);
                trace.Write(vitality.KnockbackAngle);
                trace.Write((byte)vitality.Knockback);
                trace.Write(walk.AdjacentWalls);
            }

            var actual = Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant();
            if (actual != expected || !hits.SequenceEqual(new (int, int, int, byte, int)[]
                { (8, 10, 39, 24, 9), (48, 8, 39, 8, 9), (88, 6, 39, 0xef, 9) }))
                throw new InvalidDataException($"{game} room {room} spike trace changed: {actual}; {string.Join(", ", hits)}.");

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
