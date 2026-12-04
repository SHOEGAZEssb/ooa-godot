using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class PressureRevealChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = entries.PastMakuInterior(8);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, Game.Ages).Get(room.Layout);
        using var collisions = Open($"ages-collision-{room.Variant}.orcl");
        using var terrain = Open($"ages-terrain-{room.Variant}.ortr");
        using var walking = Open("ages.orwk");
        using var artwork = Open("ages-pressure-chest.orpc");
        var proof = PressureRevealArtwork.Read(artwork);
        Require(Hash(proof.Trace) == "24625a1a9951ed79217b75844061681303ff243f4c60a3c93c9cbb3cd8f7849d" &&
            Hash(proof.Switch.Concat(proof.RevealedTile).ToArray()) ==
                "95b7f16ee7d3d6ce36a6d203730f6a3e431848e717a94876929610e5c9a53823",
            "The original pressure reveal capture differs.");
        using var stairCapture = Open("ages-maku-push.orpb");
        Require(Hash(MakuPushCapture.Read(stairCapture).RevealPuffRgba.SelectMany(frame => frame).ToArray()) ==
            "520e4d56180c2d3c903e5ee4849e66f1da3122bcb869876d00d9806bc87f4f40",
            "The original common tile-reveal puff differs.");
        var state = new RoomTileState(RoomCollision.Read(collisions, Game.Ages, room));
        var ground = new PushBlockGround(GroundWalking.Read(walking, Game.Ages), state, 8,
            new WalkingPosition(0x7800, 0xa600), 0, entries.FloorBlocksIn(layout).ToArray(),
            RoomTerrain.Read(terrain, Game.Ages, room));
        using var scripts = Open("ages.orsc");
        using var objects = Open("ages.orob");
        using var admission = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(admission, Game.Ages).AgesRoom(4, 8);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var metatiles = MetatileProperties.Read(properties, Game.Ages, selected);
        var actors = RoomObjectCatalog.Read(objects, Game.Ages).Select(4, 8);
        var catalog = DungeonScriptCatalog.Read(scripts, Game.Ages);
        var floorSwitches = RoomFloorSwitches.Admit(state, actors)
            ?? throw new InvalidDataException("The latching button was not admitted from native parts.");
        var roomScripts = new RoomRewardScripts(catalog, actors, state, metatiles, dungeon: 0);
        Require(roomScripts.Actors.Any(actor => actor is { Interaction: 0x20, Subtype: 0, Tile: 0x57 }),
            "The original button script did not bind through the common room catalog.");
        Span<byte> actual = stackalloc byte[PressureRevealArtwork.RecordSize];
        ReadOnlySpan<byte> indices = [0x87, 0x77, 0x4b, 0x3b, 0x4c, 0x4d, 0x17, 0x57];
        for (var tick = 0; tick < PressureRevealArtwork.Frames; tick++)
        {
            var native = proof.Trace.AsSpan(tick * actual.Length, actual.Length);
            ground.Tick((DPad)native[0]);
            roomScripts.Tick(null, 0, activeTriggers: floorSwitches.ActiveTriggers);
            floorSwitches.Observe(ground.Position, grounded: !ground.Pit.ControlsLocked);
            actual[0] = native[0];
            BinaryPrimitives.WriteUInt16LittleEndian(actual[1..], ground.Position.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(actual[3..], ground.Position.X);
            var mover = ground.BlockSprite ?? default;
            BinaryPrimitives.WriteUInt16LittleEndian(actual[5..], mover.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(actual[7..], mover.X);
            for (var index = 0; index < indices.Length; index++)
            {
                var cell = indices[index];
                actual[9 + index] = state.MetatileOr(cell, layout.TileAt(cell & 15, cell >> 4));
                actual[17 + index] = state.Collisions[cell];
            }
            actual[25] = floorSwitches.ActiveTriggers;
            actual[26] = (byte)(roomScripts.Puffs.Any() ? 1 : 0);
            actual[27] = (byte)ground.Vitality.Health;
            Require(actual.SequenceEqual(native),
                $"Pressure reveal update {tick + 1}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(native)}.");
        }
        Require(floorSwitches.ActiveTriggers == 1 && state.ChangedTiles.GetValueOrDefault(0x57) == TreasureChest.ClosedMetatile, "The original puzzle did not reveal its chest.");

        var (logicalCollision, logicalTerrain) = metatiles.Compose(layout, largeLogicalGroup: true);
        using var genericMovement = Open("ages.orwk");
        using var edges = Open("ages.orst");
        using var warps = Open("ages.orwp");
        var roomGround = new LogicalRoomGround(new(4, 8), selected.Tileset, logicalCollision, logicalTerrain);
        var walk = new LogicalRoomWalk(GroundWalking.Read(genericMovement, Game.Ages), OverworldEdges.Read(edges, Game.Ages),
            WarpCatalog.Read(warps, Game.Ages), _ => null, roomGround, new(0x7800, 0x1800));
        walk.EnableRewards((_, tiles) => new(catalog, actors, tiles, metatiles, selected.DungeonIndex));
        walk.EnableFloorSwitches((_, tiles) => RoomFloorSwitches.Admit(tiles, actors));
        Require(!walk.ChangedTiles.ContainsKey(0x57) && !walk.RewardPuffs.Any(), "The generic room admitted a visible chest.");
        for (var tick = 0; tick < 30; tick++)
            walk.Tick(DPad.None);
        Require(walk.ChangedTiles.GetValueOrDefault(0x17) == 0x0d &&
            walk.ChangedTiles.GetValueOrDefault(0x57) == TreasureChest.ClosedMetatile &&
            walk.ChangedTiles.GetValueOrDefault(0x57) == state.ChangedTiles[0x57],
            "A generic room visit did not press and reveal using its imported placements.");

        var mixedState = new RoomTileState(logicalCollision);
        var original = actors.Single(record => record is { Kind: RoomObjectKind.TilePart, Id: 0x09 });
        var extra = original with { Parameter = 0x18, Subtype = 1 };
        var bank = RoomFloorSwitches.Admit(mixedState, [original, extra])!;
        bank.Observe(new(0x7800, 0x1800), grounded: false);
        Require(bank.ActiveTriggers == 0, "Airborne actors must not press the floor parts.");
        bank.Observe(new(0x7800, 0x1800), grounded: true);
        bank.Observe(new(0x8800, 0x1800), grounded: true);
        Require(bank.ActiveTriggers == 3 && bank.PressedTiles.SequenceEqual(new byte[] { 0x17, 0x18 }), "The shared trigger byte lost one of its latched bits.");
        Require(RoomFloorSwitches.Admit(mixedState, [original, extra with { Subtype = 0x81 }]) is null,
            "An unsupported hold-down button leaked a partial trigger byte.");
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}
