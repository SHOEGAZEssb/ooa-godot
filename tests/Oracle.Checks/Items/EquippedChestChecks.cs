using Oracle.Core;

internal static class EquippedChestChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var ages = game == Game.Ages;
            using var native = new BinaryReader(Open("orec", "-equipped-chest"));
            Check(native.ReadBytes(5).AsSpan().SequenceEqual("OREC\x01"u8) && native.ReadByte() == (byte)game, "trace header");
            var address = native.ReadUInt16();
            var room = new LayoutAddress((byte)(address >> 8), (byte)address);
            var (spawn, facing, target, frames) = (native.ReadByte(), native.ReadByte(), native.ReadByte(), native.ReadUInt16());

            using var nativeAudio = new BinaryReader(Open("oraq", "-equipped-chest-audio"));
            Check(nativeAudio.ReadBytes(5).AsSpan().SequenceEqual("ORAQ\x01"u8) &&
                nativeAudio.ReadByte() == (byte)game && nativeAudio.ReadUInt16() == frames, "native audio trace header");
            // Compare the commands driven by this release's shared controllers; hardware
            // channel arbitration and sword clinks are verified separately.
            byte[] supported = [0x4c, 0x4d, 0x4f, 0x53, 0x6b, 0x6c, 0x71, 0x74, 0x87, 0xa3];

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
            var entryCatalog = RoomEntryCatalog.Read(entries, game);
            var blocks = entryCatalog.FloorBlocksIn(layout).ToArray();
            var waterRules = ObjectWaterHazards.Read(hazards, game);
            var placement = entryCatalog.ChestIn(room.Group, room.Index)
                ?? throw new InvalidDataException("No imported native chest.");
            Check(placement.Tile == target, "native chest address");
            using var feather = Open("orjm");
            var walker = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warp, game), _ => null, ground, RoomTileState.CellCenter(spawn));
            walker.EnableGroundEffects(initialFacing: facing);
            walker.EnableFloorBlocks(_ => new(blocks,
                OriginalFloor: cell => (layout.TileAt(cell & 15, cell >> 4), collision.Tiles[cell]),
                IsWater: tile => waterRules.IsWater(choice.CollisionIndex, tile)));
            walker.EnableChests(_ => new(placement, Original(target), choice.DungeonIndex));
            walker.EnableFeatherMotion(FeatherMotion.Read(feather, game));
            walker.Inventory.Grant(InventoryItem.Feather, 1);
            walker.Inventory.Grant(InventoryItem.Sword, 1);
            walker.EnableSword(LinkSwordArtwork.Read(sword, game), facing);
            walker.EnableSwordSpin(SwordSpinArtwork.Read(spin, game));
            var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, properties, choice.CollisionIndex);
            walker.EnableSwordTerrain(_ => cuts);
            walker.EnableRewards((_, tiles) => new(programs, actors, tiles, properties));
            for (var frame = 1; frame <= frames; frame++)
            {
                var input = native.ReadByte();
                var position = ReadPosition();
                var tile = native.ReadByte();
                var granted = native.ReadBoolean();
                var text = native.ReadUInt16();
                walker.Tick((DPad)(input & 0xf0), (ItemButtons)(input & 3));
                var commands = nativeAudio.ReadBytes(nativeAudio.ReadByte());
                var expectedAudio = commands.Where(supported.Contains).Distinct();
                Check(walker.Audio.Effects.Where(supported.Contains).SequenceEqual(expectedAudio),
                    $"native audio at {frame}: {string.Join(',', walker.Audio.Effects.Select(id => id.ToString("x2")))} vs {Convert.ToHexString(commands)}");
                Check(walker.Position == position, $"position at {frame}: {walker.Position} != {position}");
                Check(walker.MetatileAt(target, Original(target)) == tile, $"chest tile at {frame}");
                Check((ages ? walker.HasMermaidSuit : walker.HasQuestTreasure(QuestTreasure.MastersPlaque)) == granted,
                    $"treasure at {frame}");
                Check((walker.Chest?.TextRequested == true ? placement.TextId : 0) == text, $"text at {frame}");
                if (tile == TreasureChest.OpenMetatile)
                    Check(!walker.Sword.Active, $"contextual A at {frame}");
            }
            Check(native.BaseStream.ReadByte() == -1 && nativeAudio.BaseStream.ReadByte() == -1, "complete native route");
            WalkingPosition ReadPosition() => new(Y: native.ReadUInt16(), X: native.ReadUInt16());
            byte Original(int tile) => layout.TileAt(tile & 15, tile >> 4);
            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} equipped chest mismatch: {detail}.");
            }
        }
    }
}
