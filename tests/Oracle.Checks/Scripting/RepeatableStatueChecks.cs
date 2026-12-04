using Oracle.Core;

internal static class RepeatableStatueChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            using var reader = new BinaryReader(Open("orqr", "-repeat-statue"));
            if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORQR\x01"u8) || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid native statue trace.");
            var rawAddress = reader.ReadUInt16();
            var room = new LayoutAddress((byte)(rawAddress >> 8), (byte)rawAddress);
            var spawn = reader.ReadByte();
            var facing = reader.ReadByte();
            var cells = reader.ReadBytes(3);
            var count = reader.ReadByte();

            using var tileSource = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSource, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layoutSource = Open("orly");
            var layout = LayoutPack.Read(layoutSource, game).Get(choice.Layout);
            using var physical = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(physical, game, choice).Compose(layout, game == Game.Ages);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            using var walking = Open("orwk");
            using var edgeRules = Open("orst");
            using var warp = Open("orwp");
            using var entries = Open("orad");
            var entryCatalog = RoomEntryCatalog.Read(entries, game);
            var rules = entryCatalog.FloorBlocksIn(layout).ToArray();
            Check(rules.Single(rule => rule.Source == cells[0]) is
                { Allowed: DPad.Up | DPad.Right | DPad.Down | DPad.Left, Metatile: 0x2a, Settled: 0x2a }, "imported repeatable rule");
            var runner = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edgeRules, game),
                WarpCatalog.Read(warp, game), _ => null, ground, RoomTileState.CellCenter(spawn));
            runner.EnableGroundEffects(initialFacing: facing);
            runner.EnableFloorBlocks(_ => new(rules, OriginalFloor: cell =>
                (layout.TileAt(cell & 15, cell >> 4), collisions.Tiles[cell])));

            for (var frame = 1; frame <= count; frame++)
            {
                var pad = (DPad)reader.ReadByte();
                var link = ReadPosition();
                var statue = ReadPosition();
                var tiles = reader.ReadBytes(3);
                var walls = reader.ReadBytes(3);
                runner.Tick(pad);
                var live = runner.MovingBlock;
                Check(runner.Position == link, $"Link on {frame}: {runner.Position} != {link}");
                Check(live.GetValueOrDefault().Position == statue, $"moving statue on {frame}: {live} != {statue}");
                if (live is { } actor)
                    Check(actor.Metatile == 0x2a && actor.Source == cells[0], "same imported statue drives both slides");
                for (var cell = 0; cell < cells.Length; cell++)
                {
                    var index = cells[cell];
                    var tile = runner.MetatileAt(index, layout.TileAt(index & 15, index >> 4));
                    Check(tile == tiles[cell] && runner.Collisions[index] == walls[cell], $"cell {index:x2} on {frame}");
                }
            }
            Check(reader.BaseStream.ReadByte() == -1, "trace end");
            WalkingPosition ReadPosition() => new(Y: reader.ReadUInt16(), X: reader.ReadUInt16());
            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} repeatable statue mismatch: {detail}.");
            }
        }
    }
}
