using System.Security.Cryptography;
using Oracle.Core;

internal static class MakuRoadChecks
{
    internal static void VerifySouthGate(string directory)
    {
        using var entryPack = File.OpenRead(Path.Combine(directory, "ages.orad"));
        using var collisionPack = File.OpenRead(Path.Combine(directory, "ages-collision-20.orcl"));
        var catalog = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var collision = RoomCollision.Read(collisionPack, Game.Ages, catalog.PastMakuTree());
        var recipe = catalog.TileSequenceIn(1, 0x38) ?? throw new InvalidDataException("Missing the native gate recipe.");
        var tiles = new RoomTileState(collision);
        var gate = new TimedTileSequence(recipe, tiles);
        for (var tick = 1; tick <= 110; tick++)
        {
            gate.Tick();
            var stage = Math.Min(3, (tick-1) / 30);
            if (gate.Stage != stage || (stage < 3 && gate.Complete) ||
                ((tiles.Collisions[0x74] == 0) != (tick >= 31)) ||
                ((tiles.Collisions[0x73] == 0) != (tick >= 91)) ||
                (gate.Puffs.Count != 0) != (tick <= 109 && ((tick-1) % 30) < 19))
                throw new InvalidDataException($"Native gate timing changed at update {tick}.");
        }
        var reentry = new RoomTileState(collision);
        var restored = TimedTileSequence.RestoreCompleted(recipe, reentry);
        if (!restored.Complete || restored.Puffs.Count != 0 || !reentry.Collisions[0x73..0x77].SequenceEqual(new byte[4]) ||
            !catalog.EdgeWarpsIn(1, 0x38).SequenceEqual([new(1, 0x38, ScreenEdge.Down, 1, 0x48, 0x50, 0xf0, 0x80)]))
            throw new InvalidDataException("The saved gate must reload open, with the original past Lynna exit.");
    }

    internal static void VerifyPastTree(string directory)
    {
        using var entryPack = File.OpenRead(Path.Combine(directory, "ages.orad"));
        var catalog = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = catalog.PastMakuTree();
        if (room.Layout != new LayoutAddress(2, 0x38) ||
            !catalog.TileWarpsIn(4, 7).SequenceEqual([new(4, 7, 0x17, 1, 0x38, 0x52, 2)]) ||
            !catalog.TileWarpsIn(1, 0x38).SequenceEqual([new(1, 0x38, 0x52, 4, 7, 0x17, 3)]))
            throw new InvalidOperationException("The past Tree admission or its directional stair records changed.");
        using var backgroundPack = File.OpenRead(Path.Combine(directory, "ages-bg-20.orbg"));
        var background = RoomBackground.Read(backgroundPack, Game.Ages, room).RenderRgb();
        if (!Convert.ToHexString(SHA256.HashData(background)).Equals(
                "f675abe5986796d3ad62422364ea16a7f800f1a1482c3300a3659c7d5cb80afa", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The past Tree background must match the admitted CGB layout.");
    }

    internal static void Verify(string directory, bool northDoor = false)
    {
        using var entryPack = Open("ages.orad");
        var catalog = RoomEntryCatalog.Read(entryPack, Game.Ages);
        using var walkPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var tree = catalog.MakuPassage(MakuWalk.TreeRoom);
        var town = catalog.MakuPassage(MakuWalk.TownRoom);
        using var terrain = Open($"ages-terrain-{town.Variant}.ortr");
        var rooms = new Dictionary<byte, RoomCollision>();
        for (byte room = 1; room <= 4; room++)
            rooms.Add(room, CollisionFor(catalog.MakuPath(room)));

        CheckRoom(1, "c5c29f5705344abe460ce971244959842347a2043bc9f065a1ea2bc4871bda87",
            "4cf438bb5a5331ab6d62923d3e922af8622d2f26a80607427a7b600e23f57cb9");
        CheckRoom(2, "3f915036f117970b8aed3514b299fd135cbcebce2dcd34c9c41eba5292cbefae",
            "d683c8e81aeb3e8deaaf26efdf715a3b5116045ae606ce266fb580635bc946ce");

        var northernRoom = catalog.MakuPath(MakuWalk.PathTopRoom);
        using var northernTerrain = Open($"ages-terrain-{northernRoom.Variant}.ortr");
        var route = new MakuWalk(walking, CollisionFor(tree), CollisionFor(town),
            RoomTerrain.Read(terrain, Game.Ages, town), rooms, RoomTerrain.Read(northernTerrain, Game.Ages, northernRoom),
            floor: catalog.MakuRoadFloor(), tileWarps: catalog.TileWarpsIn);
        foreach (var (buttons, count) in new[]
        {
            (DPad.Down, 64), (DPad.Down, 90), (DPad.Left, 56), (DPad.Up, 42), (DPad.None, 30),
        })
        for (var tick = 0; tick < count; tick++)
            route.Tick(buttons);

        byte vramOrigin = 0;
        var scrolls = 0;
        Leg(4, 3, [(DPad.Up, 144)], "a50ade26f9d9faa91b00bd165de28bd9798a5315e79241dd2d6f0ab8ec60df97",
            "3bb4ff0746e3dd4372c950e07a79a0c75702837ba123677761b7130f16032ffc");
        Leg(3, 2, [(DPad.Up, 89), (DPad.Left, 16), (DPad.Up, 43), (DPad.Right, 16), (DPad.Up, 29)],
            "90cfa5b1a8f64ec83ffbdae0e7fe3c39134868ae1b9f2be547235d87643b0994",
            "462caac2624db1d8143f327e641b3bf8f61ebf08d08ff01fd0dd16f002f9d716");
        Leg(2, 1, [(DPad.Up, 161)], "f96c49a518e7002599a5f9bcdbdca532161c5a703c8be0b4aa49e7a9226f2061",
            "1d74a0fa296aa6f6dc6324f554a505ab0e66777e66be3e07901c14a449ae2956");
        if (northDoor)
        {
            VerifyNorthernDoors(route);
            return;
        }
        Leg(1, 2, [(DPad.Down, 4)], "05ef5066de4beb75ede67a2429702dd8fec96c06f8f6e17bc1f89054cdd40b92",
            "7739b51dfbb7e345a12cb07f13f7a12be4a637b639d92f9c8ad6dc5d68fd2ddb");
        Leg(2, 3, [(DPad.Down, 161)], "6b736cf26c327e24de223a6342b418b5dc228426c04904f75a97115185edfe10",
            "6d4beaa72bfc07e5f4294b6cc84f517fae02931f4b60e7d73847883878833011");
        Leg(3, 4, [(DPad.Down, 25), (DPad.Left, 16), (DPad.Down, 43), (DPad.Right, 16), (DPad.Down, 93)],
            "b73ddd3c9393567e199e132ea7c6beef686f73833b2fdc42322c9a015f1f94b5",
            "1eadbeac9acf61dd507d125bd18c63d908edc4c7a5542c2355272efd5fe7b13b");
        Require(vramOrigin == 0 && route.DungeonEntries == 1 &&
            route.DungeonCheckpoint == new WalkingPosition(0x7800, 0x9500), "Round trip changed the entrance checkpoint.");

        void Leg(byte from, byte to, (DPad Button, int Steps)[] input, string walkHash, string scrollHash)
        {
            var name = $"Room {from:X2} → {to:X2}";
            Require(route.Room == from && route.Phase == MakuWarpPhase.Walking, $"{name}: unexpected departure.");
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            foreach (var (button, steps) in input)
            for (var tick = 0; tick < steps; tick++)
            {
                Require(route.Phase == MakuWarpPhase.Walking, $"{name}: early room crossing.");
                route.Tick(button);
                RecordPosition();
            }
            Require(route.ScrollingTo == to && Hash(trace.ToArray()) == walkHash, $"{name}: original approach mismatch.");

            var start = route.Position;
            var direction = to < from ? ScreenEdge.Up : ScreenEdge.Down;
            trace.SetLength(0);
            for (var tick = 1; tick <= DungeonScroll.Duration; tick++)
            {
                route.Tick(direction == ScreenEdge.Up ? DPad.Down : DPad.Up); // ignored during the scroll
                var expected = DungeonScroll.AtTick(start, tick, direction, vramOrigin);
                Require(route.Position == expected.Position && route.Camera == expected.Camera,
                    $"{name}: live scroll mismatch at tick {tick}.");
                RecordPosition();
                writer.Write(expected.Scy);
                writer.Write((byte)route.Camera.X);
                writer.Write(expected.State);
                writer.Write(expected.ScrollMode);
                if (expected.IsComplete)
                    vramOrigin = expected.VramOriginY;
            }
            scrolls++;
            Require(Hash(trace.ToArray()) == scrollHash, $"{name}: original scroll registers mismatch.");
            Require(route.CompletedScrolls == scrolls && route.Room == to && route.Phase == MakuWarpPhase.Walking,
                $"{name}: did not hand off control.");

            void RecordPosition()
            {
                writer.Write(route.Position.Y);
                writer.Write(route.Position.X);
                writer.Write(unchecked((byte)route.Camera.X));
                writer.Write(unchecked((byte)route.Camera.Y));
            }
        }

        void CheckRoom(byte room, string pixels, string collisions)
        {
            var entry = catalog.MakuPath(room);
            using var stream = Open($"ages-bg-{entry.Variant}.orbg");
            var background = RoomBackground.Read(stream, Game.Ages, entry);
            Require((background.PixelWidth, background.PixelHeight) == (240, 176), "Wrong large-room size.");
            Require(Hash(background.RenderRgb()) == pixels && Hash(rooms[room].Tiles) == collisions,
                $"Room 04{room:X2} differs from the original PPU or collision.");
        }

        RoomCollision CollisionFor(RoomEntry entry)
        {
            using var stream = Open($"ages-collision-{entry.Variant}.orcl");
            return RoomCollision.Read(stream, Game.Ages, entry);
        }
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void VerifyNorthernDoors(MakuWalk route)
    {
        Grid(MakuWalk.NorthDoorAccepts, 108, 132, 6, 22,
            "cc94d61c705587f7474cbd15396dd0cf30b08b9ab603bde3f29e6b91fda4a391");
        Grid(MakuWalk.TreeDoorAccepts, 30, 50, 72, 101,
            "909af81b9c85f3e7db5be5d34e8d4ba92e2d795e16858ecef036c94b0a271b85");

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        Walk(DPad.Up, 100);
        Walk(DPad.Down, 100);
        Require(Hash(trace.ToArray()) == "ee5e4ce96217291e9b6970433f34c1be530dd699fe9938164d17ab2508b45091",
            "The original two-way staircase trace differs.");
        Require(route.Position == new WalkingPosition(0x7800, 0xa600), "Stair descent missed the starting point.");

        trace.SetLength(0);
        Walk(DPad.Up, 170);
        Require(Hash(trace.ToArray()) == "b2db26af8061893f8c80e5d79c7b07015732d126298abec8bb05c8a501f8315e",
            "The original northern doorway approach differs.");
        Require(route.Position == new WalkingPosition(0x7800, 0x0b80), "The north door lost Link's subpixel.");
        Handoff(MakuWalk.TreeRoom, new(0x2800, 0x5880), default);

        trace.SetLength(0);
        Walk(DPad.None, 4);
        Walk(DPad.Right, 13);
        Walk(DPad.Left, 8);
        Require(Hash(trace.ToArray()) == "50d0652e7f6035bf5c1332441aa94318cf6cd54260d39445683e4a3f97278c77",
            "The original Tree doorway suppression or re-entry differs.");
        Handoff(MakuWalk.PathTopRoom, new(0x7800, 0x0880), new RoomCamera(40, 0));
        Walk(DPad.None, 4);
        Require(route.Phase == MakuWarpPhase.Walking && route.DungeonEntries == 1 &&
            route.DungeonCheckpoint == new WalkingPosition(0x7800, 0x9500), "North-door re-entry changed the entrance checkpoint.");

        void Walk(DPad button, int steps)
        {
            for (var tick = 0; tick < steps; tick++)
            {
                Require(route.Phase == MakuWarpPhase.Walking, "The native doorway retriggered too early.");
                route.Tick(button);
                writer.Write(route.Position.Y);
                writer.Write(route.Position.X);
                writer.Write((byte)route.Camera.X);
                writer.Write((byte)route.Camera.Y);
                writer.Write(route.OnStairs ? (byte)6 : (byte)0);
                writer.Write(route.Phase == MakuWarpPhase.Leaving);
            }
        }

        void Handoff(byte room, WalkingPosition position, RoomCamera camera)
        {
            Require(route.Phase == MakuWarpPhase.Leaving, "No doorway request.");
            route.Tick(DPad.None);
            Require(route.Phase == MakuWarpPhase.Entering, "Native tile warp needs one source update.");
            route.Tick(DPad.None);
            Require(route.Room == room && route.Phase == MakuWarpPhase.Walking && route.Position == position &&
                route.Facing == 2 && route.Camera == camera, "Wrong doorway handoff, facing, or camera.");
        }

        static void Grid(Func<WalkingPosition, bool, bool> accepts, int x0, int x1, int y0, int y1, string hash)
        {
            var bytes = new List<byte>();
            foreach (var entered in new[] { false, true })
            for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
                bytes.Add(accepts(new WalkingPosition((ushort)(x << 8), (ushort)(y << 8)), entered) ? (byte)1 : (byte)0);
            Require(Hash(bytes.ToArray()) == hash, "Original doorway acceptance grid differs.");
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string message)
    {
        if (!matches)
            throw new InvalidOperationException(message);
    }
}
