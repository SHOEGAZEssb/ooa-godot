using Oracle.Core;

internal static class StatueSpinPuzzleChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        using var native = new BinaryReader(Open("orqp", "-statue-spin"));
        Check(native.ReadBytes(5).AsSpan().SequenceEqual("ORQP\x01"u8), "trace header");
        var address = native.ReadUInt16();
        var room = new LayoutAddress((byte)(address >> 8), (byte)address);
        var spawn = native.ReadByte();
        var facing = native.ReadByte();
        var updates = native.ReadUInt16();
        using var atlas = Open("orat");
        var choice = RoomTilesetCatalog.Read(atlas, game).SeasonsRoom(room.Group, room.Index, Season.Spring);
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
        var actors = RoomObjectCatalog.Read(objects, game).Select(room.Group, room.Index).ToArray();
        var programs = DungeonScriptCatalog.Read(scripts, game);
        var blocks = RoomEntryCatalog.Read(entries, game).FloorBlocksIn(layout).ToArray();
        var walker = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
            WarpCatalog.Read(warp, game), _ => null, ground, RoomTileState.CellCenter(spawn));
        walker.EnableGroundEffects(initialFacing: facing);
        walker.EnableFloorBlocks(_ => new(blocks, OriginalFloor: cell =>
            (layout.TileAt(cell & 15, cell >> 4), collision.Tiles[cell])));
        walker.Inventory.Grant(InventoryItem.Sword, 1);
        walker.EnableSword(LinkSwordArtwork.Read(sword, game), facing);
        walker.EnableSwordSpin(SwordSpinArtwork.Read(spin, game));
        var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, properties, choice.CollisionIndex);
        walker.EnableSwordTerrain(_ => cuts);
        RoomRewardScripts? roomScripts = null;
        walker.EnableRewards((_, tiles) => roomScripts = new(programs, actors, tiles, properties));

        for (var frame = 1; frame <= updates; frame++)
        {
            var input = native.ReadByte();
            var position = new WalkingPosition(Y: native.ReadUInt16(), X: native.ReadUInt16());
            var tile = native.ReadByte();
            var flags = native.ReadByte();
            var locked = native.ReadBoolean();
            var spinning = native.ReadBoolean();
            var puff = native.ReadBoolean();
            walker.Tick((DPad)(input & 0xf0), (input & 1) != 0 ? ItemButtons.B : ItemButtons.None);
            Check(walker.Position == position, $"position at {frame}: {walker.Position} != {position}");
            Check((walker.RoomFlags & 0x40) == (flags & 0x40), $"room flag at {frame}");
            Check(walker.MetatileAt(0x2a, 0xb1) == tile, $"stair publication at {frame}");
            Check(roomScripts?.ControlsLocked == locked && (walker.Sword.SpinningTick >= 0) == spinning,
                $"control lock or spin at {frame}");
            Check(walker.RewardPuffs.Any() == puff, $"puff timing at {frame}");
        }
        Check(native.BaseStream.ReadByte() == -1, "trace length");

        var testTiles = new RoomTileState(collision);
        var matching = new RoomRewardScripts(programs, actors, testTiles, properties);
        for (byte count = 0; count < 10; count++)
            matching.Tick(0, 0, terrainHit: new(0x17, 0x2b, false, true), swordSpinning: true);
        foreach (var hit in new byte[] { 0x27, 0x35 })
            matching.Tick(0, 0, terrainHit: new(hit, 0x2a, false, true), swordSpinning: true);
        matching.Tick(0, 0, swordSpinning: false); // Three unique hits in the previous spin are not enough.
        matching.Tick(0, 0, terrainHit: new(0x36, 0x2a, false, true), swordSpinning: true);
        Check(!matching.ControlsLocked && testTiles.ChangedTiles.Count == 0, "duplicate hits and split spins cannot solve it");

        var uncollected = new RoomTileState(collision);
        new RoomRewardScripts(programs, actors, uncollected, properties).Restore(0x40);
        Check(uncollected.ChangedTiles.Count == 0, "uncollected puzzle resets on re-entry");
        var afterCollecting = new RoomTileState(collision);
        new RoomRewardScripts(programs, actors, afterCollecting, properties).Restore(0x20);
        Check(afterCollecting.MetatileOr(0x2a, 0xb1) == 0x53, "collected prize restores the native stairs");

        Stream Open(string suffix, string infix = "")
            => File.OpenRead(Path.Combine(directory, "seasons" + infix + "." + suffix));
        static void Check(bool success, string detail)
        {
            if (!success)
                throw new InvalidDataException($"Native statue spin puzzle mismatch: {detail}.");
        }
    }
}
