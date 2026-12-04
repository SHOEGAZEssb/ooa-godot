using Oracle.Core;

internal static class BlockWaterChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var ages = game == Game.Ages;
            using var native = new BinaryReader(Open("orhb", "-block-water"));
            Check(native.ReadBytes(5).AsSpan().SequenceEqual("ORHB\x01"u8) && native.ReadByte() == (byte)game, "trace header");
            var address = native.ReadUInt16();
            var room = new LayoutAddress((byte)(address >> 8), (byte)address);
            var (spawn, facing, back, target, water, frames) = (native.ReadByte(), native.ReadByte(), native.ReadByte(),
                native.ReadByte(), native.ReadByte(), native.ReadUInt16());

            using var atlas = Open("orat");
            var catalog = RoomTilesetCatalog.Read(atlas, game);
            var choice = ages ? catalog.AgesRoom(room.Group, room.Index) : catalog.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(metatileBytes, game, choice);
            var (collision, terrain) = properties.Compose(layout, false);
            var ground = new LogicalRoomGround(room, choice.Tileset, collision, terrain);
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warp = Open("orwp");
            using var objects = Open("orob");
            using var scripts = Open("orsc");
            using var entries = Open("orad");
            using var sword = Open("orsw", "-link-swing");
            using var spin = Open("orqv", "-sword-spin");
            using var breakable = Open("orbk");
            using var hazards = Open("orhz");
            var actors = RoomObjectCatalog.Read(objects, game).Select(room.Group, room.Index).ToArray();
            var programs = DungeonScriptCatalog.Read(scripts, game);
            var blocks = RoomEntryCatalog.Read(entries, game).FloorBlocksIn(layout).ToArray();
            var waterRules = ObjectWaterHazards.Read(hazards, game);
            Check(waterRules.IsWater(choice.CollisionIndex, water) && !waterRules.IsWater(choice.CollisionIndex, 0x2a),
                "imported water hazard table");
            var walker = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warp, game), _ => null, ground, RoomTileState.CellCenter(spawn));
            walker.EnableGroundEffects(initialFacing: facing);
            walker.EnableFloorBlocks(_ => new(blocks,
                OriginalFloor: cell => (layout.TileAt(cell & 15, cell >> 4), collision.Tiles[cell]),
                IsWater: tile => waterRules.IsWater(choice.CollisionIndex, tile)));
            walker.Inventory.Grant(InventoryItem.Sword, 1);
            walker.EnableSword(LinkSwordArtwork.Read(sword, game), facing);
            walker.EnableSwordSpin(SwordSpinArtwork.Read(spin, game));
            var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, properties, choice.CollisionIndex);
            walker.EnableSwordTerrain(_ => cuts);
            walker.EnableRewards((_, tiles) => new(programs, actors, tiles, properties));
            if (ages)
                walker.SeedWaterFixture(target, water, 0x10);

            var splashUpdates = 0;
            for (var frame = 1; frame <= frames; frame++)
            {
                var input = native.ReadByte();
                var position = ReadPosition();
                var splash = ReadPosition();
                var source = native.ReadByte();
                var sourceWall = native.ReadByte();
                var lake = native.ReadByte();
                var lakeWall = native.ReadByte();
                walker.Tick((DPad)(input & 0xf0), (input & 1) != 0 ? ItemButtons.B : ItemButtons.None);
                Check(walker.Position == position, $"position at {frame}: {walker.Position} != {position}");
                Check(walker.MetatileAt(back, Original(back)) == source && walker.Collisions[back] == sourceWall,
                    $"uncovered source at {frame}");
                Check(walker.MetatileAt(target, Original(target)) == lake && walker.Collisions[target] == lakeWall,
                    $"uncovered water at {frame}");
                var splashes = walker.SwimSplashes;
                Check(splashes.Count == (splash == default ? 0 : 1), $"splash admission at {frame}");
                if (splashes.Count != 0)
                    Check(splashes.Single() == (splash, splashUpdates++), $"splash position and age at {frame}");
            }
            Check(native.BaseStream.ReadByte() == -1 && splashUpdates == 13 && walker.MovingBlock is null,
                "complete native splash");
            WalkingPosition ReadPosition() => new(Y: native.ReadUInt16(), X: native.ReadUInt16());
            byte Original(int tile) => layout.TileAt(tile & 15, tile >> 4);
            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} block water mismatch: {detail}.");
            }
        }
    }
}
