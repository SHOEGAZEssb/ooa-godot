using Oracle.Core;

internal static class LogicalDungeonScrollChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var name = game.ToString().ToLowerInvariant();
            using var tileBytes = Pack("orat");
            var tilesets = RoomTilesetCatalog.Read(tileBytes, game);
            using var layoutBytes = Pack("orly");
            var layouts = LayoutPack.Read(layoutBytes, game);
            using var floorBytes = Pack("ordl");
            var floors = DungeonLayoutCatalog.Read(floorBytes, game);
            using var walkBytes = Pack("orwk");
            var walking = GroundWalking.Read(walkBytes, game);
            using var edgeBytes = Pack("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Pack("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var proofBytes = Open($"{name}-dungeon-scroll.orld");
            using var proof = new BinaryReader(proofBytes);
            Require(proof.ReadBytes(4).AsSpan().SequenceEqual("ORLD"u8) && proof.ReadByte() == 1 &&
                proof.ReadByte() == (byte)game && proof.ReadByte() == 2, "Invalid native dungeon scroll trace header.");

            for (var test = 0; test < 2; test++)
            {
                var source = Address(proof.ReadUInt16());
                var target = Address(proof.ReadUInt16());
                var input = (DPad)proof.ReadByte();
                var start = new WalkingPosition((ushort)(proof.ReadByte() << 8), (ushort)(proof.ReadByte() << 8));
                var direction = (ScreenEdge)proof.ReadByte();
                var approachFrames = proof.ReadByte();
                var scrollFrames = proof.ReadByte();
                var room = Load(source);
                var neighbor = Load(target);
                Require(floors.Neighbor(source, room.DungeonIndex, direction) == target, "The imported dungeon layout chose the wrong room.");
                Require(scrollFrames == DungeonScroll.DurationFor(direction), "The shared scroll has the wrong native length.");

                var session = new LogicalRoomWalk(walking, edges, warps, address => address == target ? neighbor : null, room, start);
                session.EnableDungeonFloors(floors);
                for (var tick = 1; tick <= approachFrames; tick++)
                {
                    session.Tick(input);
                    var expected = ReadPosition(proof);
                    var requested = proof.ReadByte() != 0;
                    Require(session.Position == expected && (session.Scrolling is not null) == requested,
                        $"{game} {source} approach {tick}: {session.Position} versus {expected}, request {session.Scrolling}.");
                }
                Require(session.Destination == target && session.Scrolling == direction &&
                    session.LargeScrollFrame is { State: 3 }, $"{game} {source}: no catalog-built dungeon scroll request.");
                for (var tick = 1; tick <= scrollFrames; tick++)
                {
                    session.Tick(DPad.None);
                    var position = ReadPosition(proof);
                    var x = proof.ReadByte();
                    var y = proof.ReadByte();
                    var scy = proof.ReadByte();
                    var state = proof.ReadByte();
                    var mode = proof.ReadByte();
                    Require(session.LargeScrollFrame is { } frame && frame.Position == position &&
                        unchecked((byte)frame.Camera.X) == x && unchecked((byte)frame.Camera.Y) == y && frame.Scy == scy &&
                        frame.State == state && frame.ScrollMode == mode,
                        $"{game} {source} scroll {tick}: expected {position}, camera {x:x2},{y:x2}, SCY {scy:x2}, state {state}/{mode}; got {session.LargeScrollFrame}.");
                    Require(session.Room.Address == (tick == scrollFrames ? target : source), "Room swapped before the native handoff.");
                }
                Require(session.Scrolling is null && session.Position == session.LargeScrollFrame!.Value.Position, "Native scroll did not release input.");
            }
            Require(proofBytes.ReadByte() == -1, "Unexpected bytes in the original dungeon scroll trace.");

            LogicalRoomGround Load(LayoutAddress address)
            {
                var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                    : tilesets.SeasonsRoom(address.Group, address.Index, Season.Spring);
                var layout = layouts.Get(choice.Layout);
                using var tiles = Open($"{name}-metatiles-{MetatileProperties.Key(choice)}.ormt");
                var (collision, terrain) = MetatileProperties.Read(tiles, game, choice).Compose(layout, true);
                return new(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
            }
            Stream Open(string file) => File.OpenRead(Path.Combine(directory, file));
            Stream Pack(string suffix) => Open($"{name}.{suffix}");
        }
    }

    private static WalkingPosition ReadPosition(BinaryReader reader)
    {
        var y = reader.ReadUInt16();
        return new(reader.ReadUInt16(), y);
    }

    private static LayoutAddress Address(ushort value) => new((byte)(value >> 8), (byte)value);

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
