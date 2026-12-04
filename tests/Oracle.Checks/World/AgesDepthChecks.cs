using Oracle.Core;

internal static class AgesDepthChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        using var rulesFile = Open("orde");
        var rules = UnderwaterSurfaceRules.Read(rulesFile, game);
        using var masks = Open("orpb", "-water-depth");
        using var probe = new BinaryReader(masks);
        Expect(probe.ReadBytes(5).AsSpan().SequenceEqual("ORPB\x01"u8), "mask trace header");
        var maskRoomCount = probe.ReadByte();
        Expect(maskRoomCount == 5, "underwater mask coverage");
        for (var index = 0; index < maskRoomCount; index++)
        {
            var id = probe.ReadUInt16();
            var tested = new LayoutAddress((byte)(id >> 8), (byte)id);
            for (var clean = 0; clean < 2; clean++)
            for (var y = 0; y < 8; y++)
            for (var x = 0; x < 10; x++)
            {
                var cell = (byte)(y * 16 + x);
                Expect(rules.CanSurface(tested, cell, clean != 0) == probe.ReadBoolean(),
                    $"original surfacing permission in {tested}, tile {cell:x2}, clean={clean}");
            }
        }
        Expect(masks.ReadByte() == -1, "trailing mask trace data");
        using var cases = Open("orpd", "-water-depth");
        using var native = new BinaryReader(cases);
        Expect(native.ReadBytes(5).AsSpan().SequenceEqual("ORPD\x01"u8), "trace header");
        var count = native.ReadByte();
        Expect(count == 4, "four native overworld routes");
        using var layoutsInput = Open("orly");
        var layouts = LayoutPack.Read(layoutsInput, game);
        using var tilesetInput = Open("orat");
        var tilesets = RoomTilesetCatalog.Read(tilesetInput, game);
        using var walkInput = Open("orwk");
        var walking = GroundWalking.Read(walkInput, game);
        using var edgesInput = Open("orst");
        var edges = OverworldEdges.Read(edgesInput, game);
        using var warpsInput = Open("orwp");
        var warps = WarpCatalog.Read(warpsInput, game);
        using var surfaceInput = Open("orws");
        var surfaces = WarpSurfaces.Read(surfaceInput, game);
        using var flippersInput = Open("orfi");
        var flippers = FlipperMotion.Read(flippersInput, game);
        using var spritesInput = Open("orma", "-mermaid");
        var sprites = MermaidArtwork.Read(spritesInput);
        Expect(sprites.PoseCount >= 8, "four underwater directions have genuine movement sprites");

        for (var index = 0; index < count; index++)
        {
            var address = native.ReadUInt16();
            var room = new LayoutAddress((byte)(address >> 8), (byte)address);
            var submerged = room with { Group = (byte)(room.Group + 2) };
            var spawn = native.ReadByte();
            var tile = native.ReadByte();
            var updates = native.ReadByte();
            var facing = native.ReadByte();
            var above = Ground(room);
            var below = Ground(submerged);
            var walk = new LogicalRoomWalk(walking, edges, warps, address => address == room ? above : address == submerged ? below : null,
                above, RoomTileState.CellCenter(spawn));
            walk.EnableGroundEffects(initialFacing: 2);
            walk.EnableFlipperMotion(flippers);
            walk.EnableTileDoorways(surfaces, ground => Map(ground.Address));
            walk.EnableUnderwaterSurfaceRules(rules);
            walk.GrantMermaidSuit();
            for (var frame = 1; frame <= updates; frame++)
            {
                var keys = native.ReadByte();
                var stage = native.ReadByte();
                var at = ReadPosition();
                walk.Tick((DPad)(keys & 0xf0), (ItemButtons)(keys & 3));
                var comparePosition = index == 0;
                Expect((byte)walk.Swimming == (stage & 0x7f) && walk.Submerged == ((stage & 0x80) != 0) &&
                    (!comparePosition || walk.Position == at),
                    $"Ages ${address:x4} surface update {frame}, native/clone position {at}/{walk.Position}, state {stage:x2}/{walk.Swimming}");
            }
            Expect(walk.DepthTransition && walk.Destination == submerged, $"Ages ${address:x4} selected underwater counterpart");
            var exitFade = native.ReadByte();
            var entryFade = native.ReadByte();
            var destination = ReadPosition();
            VerifyFade(submerged, destination, exitFade, entryFade);
            Expect(walk.Facing == facing && walk.Underwater && RoomTerrain.TileUnder(walk.Position) == tile, "native arrival pose");

            var underUpdates = native.ReadByte();
            for (var frame = 1; frame <= underUpdates; frame++)
            {
                var keys = native.ReadByte();
                var expected = native.ReadByte();
                var at = ReadPosition();
                walk.Tick((DPad)(keys & 0xf0), (ItemButtons)(keys & 3));
                Expect((byte)walk.Swimming == expected && walk.Position == at,
                    $"Ages ${address:x4} underwater update {frame}, native/clone position {at}/{walk.Position}");
            }
            var returnTile = native.ReadByte();
            var returned = ReadPosition();
            Expect(walk.DepthTransition && walk.Destination == room, "B returns to the matching era, not a shared fixed room");
            VerifyFade(room, returned, exitFade, entryFade);
            Expect(!walk.Underwater && RoomTerrain.TileUnder(walk.Position) == returnTile, "native surface arrival");

            void VerifyFade(LayoutAddress end, WalkingPosition position, int outUpdates, int inUpdates)
            {
                for (var age = 1; age < outUpdates; age++)
                {
                    walk.Tick(DPad.None);
                    Expect(walk.Room.Address != end && walk.DepthFade == age, $"uninterrupted white fade-out at {age}");
                }
                walk.Tick(DPad.None);
                Expect(walk.Room.Address == end && walk.Position == position && walk.DepthFade == 31, "warp lands on native tile center");
                for (var age = 1; age < inUpdates; age++)
                {
                    walk.Tick(DPad.None);
                    Expect(walk.DepthTransition && walk.DepthFade == Math.Min(31, 32 - age), $"incoming palette fade at {age}");
                }
                walk.Tick(DPad.None);
                Expect(!walk.DepthTransition, "fade releases player control");
            }
        }
        Expect(cases.ReadByte() == -1, "trailing native depth data");

        WalkingPosition ReadPosition() => new(Y: native.ReadUInt16(), X: native.ReadUInt16());
        Stream Open(string suffix, string infix = "") => File.OpenRead(Path.Combine(directory, "ages" + infix + "." + suffix));

        RoomMetatileMap Map(LayoutAddress address)
        {
            var choice = tilesets.AgesRoom(address.Group, address.Index);
            return new(layouts.Get(choice.Layout), choice.CollisionIndex);
        }

        LogicalRoomGround Ground(LayoutAddress address)
        {
            var choice = tilesets.AgesRoom(address.Group, address.Index);
            using var propsFile = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var props = MetatileProperties.Read(propsFile, game, choice);
            var (collisions, terrain) = props.Compose(layouts.Get(choice.Layout), false);
            return new(address, choice.Tileset, collisions, terrain);
        }
    }

    private static void Expect(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidDataException($"Water depth mismatch: {detail}.");
    }
}
