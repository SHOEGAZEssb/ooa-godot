using System.Security.Cryptography;
using Oracle.Core;

internal static class PastMakuDoorChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var town = entries.PastMakuGate(inside: false);
        var road = entries.PastMakuGate(inside: true);
        Require(town.Layout == new LayoutAddress(3, 0x48) && road.Layout == new LayoutAddress(4, 0x0d),
            "Wrong original past layout identity.");
        var townCollision = Load(town);
        var roadCollision = Load(road);
        using var terrain = Open($"ages-terrain-{town.Variant}.ortr");
        using var walking = Open("ages.orwk");
        using var text = Open("ages-maku-past-title.ordg");
        Require(Hash(roadCollision.Tiles) == "89c6cb5b01b6bca0915f4a6a20f543002f9e8386de14dad166e0a64d7b1eff61",
            "Wrong original past entrance collision.");
        CheckBackground(town, "d11bd32a4eae1b553ec10e11261a13666fc88cb9dc448548a267cc59bbab3b0e");
        CheckBackground(road, "7ddd376e6bced3867500d1371d4c444609d13363589380d871d85be9ae1af101");
        var walk = new MakuWalk(GroundWalking.Read(walking, Game.Ages), tree: null, townCollision,
            RoomTerrain.Read(terrain, Game.Ages, town), new Dictionary<byte, RoomCollision> { [0x0d] = roadCollision }, past: true);

        using var raw = new MemoryStream();
        using var writer = new BinaryWriter(raw);
        for (var tick = 0; tick < 5; tick++)
        {
            walk.Tick(DPad.Up);
            Position();
            writer.Write((byte)(walk.Phase == MakuWarpPhase.Walking ? 1 : 0));
        }
        CheckTrace("fe758b8236f5e1ca506115f4f9f32bc64f8965d38b8136e49ae317427cd1a0cc", "past doorway approach");
        Require(walk.Phase == MakuWarpPhase.Leaving && walk.RoomGroup == 1, "The original door did not request its warp.");
        walk.Tick(DPad.None);
        for (var tick = 0; tick < 29; tick++)
        {
            walk.Tick(DPad.None);
            Position();
        }
        CheckTrace("8922f73a5861073347c34efefd6f515811a19b9b14d7cce4dd8700d9083d9336", "past walk-in");
        Require(walk.RoomGroup == 4 && walk.Room == 0x0d && walk.Camera == new RoomCamera(40, 48) &&
            walk.Phase == MakuWarpPhase.Walking && walk.DungeonCheckpoint == new WalkingPosition(0x7800, 0x9500),
            "Wrong past Maku Road admission or checkpoint.");

        var title = NativeTextbox.Read(text, expectedIndex: 0x0d);
        Require(title.ImageCount == 9 && title.Top == 8, "The native past title had different art or placement.");
        title.Open();
        for (var index = 0; index < 87; index++)
        {
            Require(title.IsOpen && title.AwaitsInput == (index == 85), "The past title did not use its native gate.");
            title.Tick(title.AwaitsInput);
        }
        Require(!title.IsOpen, "The native title did not close.");

        for (var tick = 0; tick < 21; tick++)
        {
            walk.Tick(DPad.Down);
            Position();
            writer.Write((byte)walk.Camera.X);
            writer.Write((byte)walk.Camera.Y);
            writer.Write((byte)0); // dry ordinary ground
            writer.Write((byte)(walk.Phase == MakuWarpPhase.Walking ? 0 : 1));
        }
        CheckTrace("63f524ca2db5ce9691ba0c527a948d168974118e88187770731ec0c52c4055e4", "past return approach");
        for (var tick = 0; tick < 17; tick++)
        {
            walk.Tick(DPad.None);
            Position();
        }
        CheckTrace("791b5481bb83cbd692587358864339820c66a0d25cc1fce68023c5152cb83890", "past walk-off");
        walk.Tick(DPad.None);
        Require(walk.CompletedWarps == 2 && walk.Phase == MakuWarpPhase.Walking && walk.RoomGroup == 1 &&
            walk.Room == MakuWalk.TownRoom && walk.Position == new WalkingPosition(0x1800, 0x2800) && walk.Facing == 2,
            "The original return spawn differs.");
        walk.Tick(DPad.None);
        Require(walk.Phase == MakuWarpPhase.Walking, "The doorway retriggered without leaving its entered tile.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        RoomCollision Load(RoomEntry entry)
        {
            using var pack = Open($"ages-collision-{entry.Variant}.orcl");
            return RoomCollision.Read(pack, Game.Ages, entry);
        }
        void CheckBackground(RoomEntry entry, string digest)
        {
            using var pack = Open($"ages-bg-{entry.Variant}.orbg");
            Require(Hash(RoomBackground.Read(pack, Game.Ages, entry).RenderRgb()) == digest, $"PPU pixels differ in {entry.Layout}.");
        }
        void Position()
        {
            writer.Write(walk.Position.Y);
            writer.Write(walk.Position.X);
        }
        void CheckTrace(string digest, string step)
        {
            var actual = Hash(raw.ToArray());
            Require(actual == digest, $"Native {step} trace differs: {actual}.");
            raw.SetLength(0);
        }
    }

    internal static void VerifyRescueArrival(string directory)
    {
        using var entryPack = Open("ages.orad");
        using var inputPack = Open("ages.orwk");
        using var actorPack = Open("ages.orfl");
        using var swordPack = Open("ages-link-swing.orsw");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var arrival = entries.TileWarpsIn(4, 7).Single();
        var walk = new MakuWalk(GroundWalking.Read(inputPack, Game.Ages), Load(entries.PastMakuTree()),
            Load(entries.PastMakuGate(inside: false)), past: true, actorMotion: ActorMotion.Read(actorPack, Game.Ages),
            sword: LinkSwordArtwork.Read(swordPack, Game.Ages), encounter: entries.EncounterIn, encounterStoryState: 1);

        walk.StartAtTileArrival(arrival);
        for (var tick = 0; tick < 3; tick++)
            walk.Tick(DPad.None);
        Require(walk.RoomGroup == 1 && walk.Room == MakuWalk.TreeRoom && walk.CompletedWarps == 1 &&
            walk.Position == new WalkingPosition(0x2800, 0x5800) && walk.SuppressedWarpTile == 0x52 &&
            walk.Opening is not null && walk.Restrictions.HasFlag(LinkRestrictions.Movement),
            "The original stair arrival must admit the unsaved scene.");

        var story = entries.EncounterIn(walk.RoomGroup, walk.Room)!.Opening!;
        Until(() => walk.EncounterText is not null);
        Require(walk.EncounterText == story.FirstLine, "The unsaved actor must open the first line.");
        for (var tick = 0; tick < 30; tick++)
            walk.Tick(DPad.Up, swordHeld: true);
        Require(walk.EncounterText == story.FirstLine && walk.Position == walk.Respawn && !walk.Sword.Active,
            "The first line must wait and block gameplay, even while movement and sword are held.");
        walk.CloseEncounterText();
        Until(() => walk.EncounterText is not null);
        Require(walk.EncounterText == story.SecondLine, "The Sprout did not open the second line.");
        walk.CloseEncounterText();
        Until(() => walk.Opening?.ReadyToApproach == true);
        for (var tick = 0; tick < 120; tick++)
            walk.Tick(DPad.None);
        Require(walk.Opening?.ReadyToApproach == true && walk.Position == walk.Respawn && walk.EncounterText is null,
            "The challenge must wait for Link, independent of any capture timing.");
        Until(() => walk.EncounterText is not null, DPad.Up);
        Require(walk.EncounterText == story.Challenge && walk.Position != walk.Respawn, "Live movement did not trigger the challenge.");
        walk.CloseEncounterText();
        Until(() => walk.Opening is null && walk.ActiveArchers == 2);
        walk.Tick(DPad.None, swordHeld: true);
        Require(walk.Sword.Active && walk.Observer is not null, "Live combat did not accept the sword or retain the observer.");

        void Until(Func<bool> condition, DPad input = DPad.None)
        {
            for (var tick = 0; tick < 500 && !condition(); tick++)
                walk.Tick(input);
            Require(condition(), "The rescue scene did not advance to the required phase.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        RoomCollision Load(RoomEntry entry)
        {
            using var pack = Open($"ages-collision-{entry.Variant}.orcl");
            return RoomCollision.Read(pack, Game.Ages, entry);
        }
    }

    internal static void VerifyEastBlock(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        using var layoutPack = Open("ages.orly");
        using var walking = Open("ages.orwk");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var layouts = LayoutPack.Read(layoutPack, Game.Ages);
        var room = entries.PastMakuInterior(0x0a);
        var layout = layouts.Get(room.Layout);
        var rules = entries.FloorBlocksIn(layout).ToArray();
        const DPad allDirections = DPad.Up | DPad.Right | DPad.Down | DPad.Left;
        Require(rules is [{ Source: 0x77, Allowed: allDirections, Floor: 0xa0, Settled: 0x1d }],
            "The original layout and tile tables must supply the ordinary block.");
        using var source = Open($"ages-collision-{room.Variant}.orcl");
        using var terrain = Open($"ages-terrain-{room.Variant}.ortr");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        var data = new LogicalRoomGround(room.Layout, room.Tileset, RoomCollision.Read(source, Game.Ages, room),
            RoomTerrain.Read(terrain, Game.Ages, room));
        var ground = new LogicalRoomWalk(GroundWalking.Read(walking, Game.Ages), OverworldEdges.Read(edgePack, Game.Ages),
            WarpCatalog.Read(warpPack, Game.Ages), _ => null, data, new WalkingPosition(0x7800, 0xa600));
        ground.EnableGroundEffects(initialFacing: 0);
        ground.EnableFloorBlocks(_ => new(rules));
        using var raw = new MemoryStream();
        using var writer = new BinaryWriter(raw);
        ReadOnlySpan<(DPad, int)> route = [(DPad.Up, 38), (DPad.Left, 16), (DPad.Up, 8), (DPad.Right, 60),
            (DPad.Left, 8), (DPad.Up, 40), (DPad.Right, 119)];
        foreach (var (input, total) in route)
            for (var tick = 0; tick < total; tick++)
            {
                ground.Tick(input);
                writer.Write(ground.Position.Y);
                writer.Write(ground.Position.X);
                for (var x = 6; x <= 8; x++)
                    writer.Write(ground.ChangedTiles.GetValueOrDefault(0x70 + x, layout.TileAt(x, 7)));
                writer.Write(ground.Collisions[0x77]);
                writer.Write(ground.Collisions[0x78]);
                writer.Write(ground.MovingBlock?.Position.Y ?? 0);
                writer.Write(ground.MovingBlock?.Position.X ?? 0);
            }
        var actual = Hash(raw.ToArray());
        Require(actual == "a2c28a8fd620dded3454aeed14ceb68df3ae305e39163ab84b960b2d7674a595",
            $"The native east block approach differs: {actual}.");
        Require(ground.Position == new WalkingPosition(0xea00, 0x5200),
            "The original approach must reach the east edge.");
        var east = entries.PastMakuInterior(0x0b);
        using var destination = Open($"ages-collision-{east.Variant}.orcl");
        var collision = RoomCollision.Read(destination, Game.Ages, east);
        Require(entries.MakuRoadFloor(true).Neighbor(room.Layout.Index, ScreenEdge.Right) == east.Layout.Index &&
            collision.Tiles[0x50] == 0 && collision.Tiles[0x07] == 15,
            "The native loader must substitute the entering west shutter only.");
    }

    internal static void VerifyEastScroll()
    {
        using var raw = new MemoryStream();
        using var writer = new BinaryWriter(raw);
        var duration = DungeonScroll.DurationFor(ScreenEdge.Right);
        Require(duration == 56, "Wrong original horizontal scroll duration.");
        for (var tick = 1; tick <= duration; tick++)
        {
            var frame = DungeonScroll.AtTick(new WalkingPosition(0xea00, 0x5200), tick, ScreenEdge.Right);
            writer.Write(frame.Position.Y);
            writer.Write(frame.Position.X);
            writer.Write((byte)frame.Camera.X);
            writer.Write((byte)frame.Camera.Y);
            writer.Write(frame.State);
            writer.Write(frame.ScrollMode);
        }
        // Exclude the transient hardware map registers; the trace covers camera,
        // Link and handoff, not how the original streams columns to circular VRAM.
        Require(Hash(raw.ToArray()) == "5d9e00187eb29dee638bd12fe91865d319b144b7958a37e9fe7b5ca3fe408094",
            "The original east scroll differs.");
    }

    internal static void VerifyInterior(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var town = entries.PastMakuGate(inside: false);
        var entry = entries.PastMakuGate(inside: true);
        var interior = entries.PastMakuInterior();
        var floor = entries.MakuRoadFloor(past: true);
        Require(floor.Neighbor(0x0d, ScreenEdge.Up) == 0x0c && floor.Neighbor(0x0c, ScreenEdge.Up) == 0x0a &&
            floor.Neighbor(0x0a, ScreenEdge.Left) == 0x09 && floor.Neighbor(0x0d, ScreenEdge.Down) is null,
            "The original dungeon floor topology differs.");
        using var walking = Open("ages.orwk");
        using var terrain = Open($"ages-terrain-{town.Variant}.ortr");
        var interiorCollision = Load(interior);
        using var backdrop = Open($"ages-bg-{interior.Variant}.orbg");
        Require(Hash(interiorCollision.Tiles) == "d9f96d3e248edf805718742dc27517ce846e06fbdf729ffc42738a5437f187fe",
            "The interior collisions differ from the original.");
        Require(Hash(RoomBackground.Read(backdrop, Game.Ages, interior).RenderRgb()) ==
            "c89afd9472ba884146d76a4c1a7c9c124b26cf3c8c1b3aff806c77496f6daf02", "The interior PPU pixels differ.");
        var route = new MakuWalk(GroundWalking.Read(walking, Game.Ages), tree: null, Load(town),
            RoomTerrain.Read(terrain, Game.Ages, town), new Dictionary<byte, RoomCollision>
            {
                [0x0d] = Load(entry), [0x0c] = interiorCollision,
            }, past: true, floor: floor);
        for (var tick = 0; tick < 5; tick++)
            route.Tick(DPad.Up);
        for (var tick = 0; tick < 30; tick++)
            route.Tick(DPad.None);
        byte vramOrigin = 0;
        Leg(DPad.Up, 144, ScreenEdge.Up, 0x0c,
            "a50ade26f9d9faa91b00bd165de28bd9798a5315e79241dd2d6f0ab8ec60df97",
            "3bb4ff0746e3dd4372c950e07a79a0c75702837ba123677761b7130f16032ffc");
        Leg(DPad.Down, 4, ScreenEdge.Down, 0x0d,
            "05ef5066de4beb75ede67a2429702dd8fec96c06f8f6e17bc1f89054cdd40b92",
            "1eadbeac9acf61dd507d125bd18c63d908edc4c7a5542c2355272efd5fe7b13b");
        Require(route.Position == new WalkingPosition(0x7800, 0x0900) &&
            route.DungeonEntries == 1 && route.CompletedScrolls == 2, "The return scroll reopened the title or misplaced Link.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        RoomCollision Load(RoomEntry room)
        {
            using var pack = Open($"ages-collision-{room.Variant}.orcl");
            return RoomCollision.Read(pack, Game.Ages, room);
        }

        void Leg(DPad input, int ticks, ScreenEdge direction, byte destination, string approachHash, string scrollHash)
        {
            using var bytes = new MemoryStream();
            using var trace = new BinaryWriter(bytes);
            for (var tick = 0; tick < ticks; tick++)
            {
                route.Tick(input);
                PositionAndCamera();
            }
            Require(route.ScrollingTo == destination && route.ScrollDirection == direction &&
                Hash(bytes.ToArray()) == approachHash, $"The approach to original room {destination:x2} differs.");
            var start = route.Position;
            bytes.SetLength(0);
            for (var tick = 1; tick <= DungeonScroll.Duration; tick++)
            {
                route.Tick(DPad.Left);
                var frame = DungeonScroll.AtTick(start, tick, direction, vramOrigin);
                Require(route.Position == frame.Position && route.Camera == frame.Camera, $"Scroll differs at tick {tick}.");
                PositionAndCamera();
                trace.Write(frame.Scy);
                trace.Write((byte)frame.Camera.X);
                trace.Write(frame.State);
                trace.Write(frame.ScrollMode);
                if (frame.IsComplete)
                    vramOrigin = frame.VramOriginY;
            }
            Require(route.Room == destination && Hash(bytes.ToArray()) == scrollHash,
                $"The native scroll trace to {destination:x2} differs.");

            void PositionAndCamera()
            {
                trace.Write(route.Position.Y);
                trace.Write(route.Position.X);
                trace.Write((byte)route.Camera.X);
                trace.Write((byte)route.Camera.Y);
            }
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}
