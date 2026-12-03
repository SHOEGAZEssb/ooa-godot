using Oracle.Core;
using System.Buffers.Binary;

internal static class LogicalKeyDoorChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        const int DoorFrameSize = 16;
        const int ScrollFrameSize = 9;
        var source = new LayoutAddress(4, 0x0a);
        var target = new LayoutAddress(4, 0x09);
        using var tileBytes = Open("ages.orat");
        using var layoutBytes = Open("ages.orly");
        using var floorBytes = Open("ages.ordl");
        using var entryBytes = Open("ages.orad");
        using var walkBytes = Open("ages.orwk");
        using var edgeBytes = Open("ages.orst");
        using var warpBytes = Open("ages.orwp");
        var tilesets = RoomTilesetCatalog.Read(tileBytes, game);
        var layouts = LayoutPack.Read(layoutBytes, game);
        var floors = DungeonLayoutCatalog.Read(floorBytes, game);
        var entries = RoomEntryCatalog.Read(entryBytes, game);
        var walking = GroundWalking.Read(walkBytes, game);
        var edges = OverworldEdges.Read(edgeBytes, game);
        var warps = WarpCatalog.Read(warpBytes, game);
        var first = Load(source);
        var second = Load(target);
        var firstDoor = entries.SmallKeyDoorsIn(first.Layout).Single(door => door.Kind.Edge == ScreenEdge.Left);
        var secondDoor = entries.EntryShuttersIn(second.Layout).Single(door => door.Edge == ScreenEdge.Right);
        Require(floors.Neighbor(source, first.Ground.DungeonIndex, ScreenEdge.Left) == target,
            "The original locked passage has no native adjacent room.");

        using var native = new BinaryReader(Open("ages-key-door.orkd"));
        Require(native.ReadBytes(5).AsSpan().SequenceEqual("ORKD\x01"u8), "Invalid native key door proof.");
        native.BaseStream.Position += 2 * 16 * 16 * 3 + 24 * 24 * 4;
        var scroll = DungeonScroll.DurationFor(ScreenEdge.Left);
        var scrollFrames = native.ReadBytes(scroll * ScrollFrameSize);
        var doorFrames = native.ReadBytes(245 * DoorFrameSize);
        Require(native.BaseStream.ReadByte() == -1 && scrollFrames.Length == scroll * ScrollFrameSize &&
            doorFrames.Length == 245 * DoorFrameSize, "Invalid native key door frame count.");

        var withoutKey = Session(Position(Frame(200)[1..]));
        for (var tick = 0; tick < 50; tick++)
            withoutKey.Tick(DPad.Left);
        Require(withoutKey.Scrolling is null && withoutKey.Room.Address == source &&
            withoutKey.KeyDoors is { } closed && closed.MetatileAt(firstDoor.Tile) == firstDoor.Kind.Closed &&
            closed.CollisionAt(firstDoor.Tile) != 0, "A locked door opened without a key.");

        var withKey = Session(Position(Frame(200)[1..]));
        withKey.DungeonItems.Keys.Grant(first.Ground.DungeonIndex);
        for (var tick = 201; tick <= 243; tick++)
        {
            withKey.Tick(DPad.Left);
            var expected = Frame(tick);
            var door = withKey.KeyDoors!;
            Require(withKey.Room.Address == source && withKey.Position == Position(expected[1..]) &&
                door.MetatileAt(firstDoor.Tile) == expected[8] && door.CollisionAt(firstDoor.Tile) == expected[9] &&
                door.Pressure == expected[10] && withKey.DungeonItems.Keys.Count(first.Ground.DungeonIndex) == expected[12] &&
                (door.KeySprite?.Height ?? 0) == unchecked((sbyte)expected[15]),
                $"Native key door differs on update {tick}: Link {withKey.Position}, pressure {door.Pressure}, " +
                $"tile {door.MetatileAt(firstDoor.Tile):x2}, collision {door.CollisionAt(firstDoor.Tile)}.");
        }

        Require(withKey.Scrolling == ScreenEdge.Left && withKey.Destination == target, "The unlocked passage did not request its native scroll.");
        // This recording inherits the hardware circular-map origin from an earlier vertical scroll.
        // Compare the shared horizontal motion, not that carried PPU latch.
        for (var tick = 1; tick <= scroll; tick++)
        {
            withKey.Tick(DPad.None);
            var expected = scrollFrames.AsSpan((tick - 1) * ScrollFrameSize, ScrollFrameSize);
            Require(withKey.LargeScrollFrame is { } frame && withKey.Position == Position(expected) &&
                unchecked((byte)frame.Camera.X) == expected[4] && unchecked((byte)frame.Camera.Y) == expected[5] &&
                frame.State == expected[7] && frame.ScrollMode == expected[8],
                $"Native westward scroll differs on update {tick}: {withKey.LargeScrollFrame}.");
        }
        Require(withKey.Room.Address == target && withKey.Position == Position(Frame(244)[1..]) &&
            withKey.ChangedTiles.TryGetValue(secondDoor.Tile, out var oppositeMetatile) && oppositeMetatile == Frame(244)[8],
            "The receiving shutter was not open at the native arrival.");
        for (var tick = 0; tick < 80 && withKey.Room.Address != source; tick++)
            withKey.Tick(DPad.Right);
        Require(withKey.Room.Address == source && withKey.KeyDoors is { } restored &&
            restored.MetatileAt(firstDoor.Tile) == firstDoor.Kind.Open && restored.CollisionAt(firstDoor.Tile) == 0 &&
            withKey.DungeonItems.Keys.Count(first.Ground.DungeonIndex) == 0,
            "Returning to the original lock failed to restore it without another key.");

        ReadOnlySpan<byte> Frame(int tick) => doorFrames.AsSpan(tick * DoorFrameSize, DoorFrameSize);
        LogicalRoomWalk Session(WalkingPosition position)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps,
                address => address == source ? first.Ground : address == target ? second.Ground : null, first.Ground, position);
            walk.EnableGroundEffects(initialFacing: (int)ScreenEdge.Left);
            walk.EnableDungeonFloors(floors);
            walk.EnableDungeonDoors(room =>
            {
                var layout = room.Address == source ? first.Layout : second.Layout;
                return new(entries.SmallKeyDoorsIn(layout).ToArray(), entries.EntryShuttersIn(layout).ToArray());
            });
            return walk;
        }

        (LogicalRoomGround Ground, RoomLayout Layout) Load(LayoutAddress address)
        {
            var choice = tilesets.AgesRoom(address.Group, address.Index);
            var layout = layouts.Get(choice.Layout);
            using var tiles = Open($"ages-metatiles-{MetatileProperties.Key(choice)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(tiles, game, choice).Compose(layout, true);
            return (new(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex }, layout);
        }
        Stream Open(string file) => File.OpenRead(Path.Combine(directory, file));
    }

    private static WalkingPosition Position(ReadOnlySpan<byte> bytes)
        => new(BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]), BinaryPrimitives.ReadUInt16LittleEndian(bytes));

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
