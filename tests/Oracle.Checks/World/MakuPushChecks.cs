using System.Security.Cryptography;
using Oracle.Core;

internal static class MakuPushChecks
{
    internal static void Verify(string directory)
    {
        using var walkPack = Open("ages.orwk");
        using var raw = Open("ages-maku-push.orpb");
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var capture = MakuPushCapture.Read(raw);
        if (capture.Traces.Count != 3)
            throw new InvalidDataException("Missing push input cases.");
        using var art = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var frame in capture.PatchesRgb.Concat(capture.ActorsRgba))
            art.AppendData(frame);
        if (Convert.ToHexString(art.GetHashAndReset()).ToLowerInvariant() !=
            "052e67ab6c421ff01f7327d6762eda2eaa424c9c1f8a0db952d11d979242149c")
            throw new InvalidDataException("Original pushblock/stair pixels differ.");
        for (var scenario = 0; scenario < capture.Traces.Count; scenario++)
        {
            var (walk, room) = LoadPuzzle(directory, walking);
            const int NativeBlockDestination = 0x2b;
            var samples = capture.Traces[scenario];
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var expected = samples[tick];
                walk.Tick(expected.Keys);
                var actual = new MakuPushSample(expected.Keys, walk.Position, walk.BlockPosition,
                    walk.SourceMetatile, walk.MetatileAt(NativeBlockDestination), walk.StairMetatile,
                    walk.Collisions[walk.SourceTile], walk.Collisions[NativeBlockDestination],
                    walk.Collisions[walk.StairTile], walk.EnemyGate, walk.RoomFlags,
                    walk.PuffFrame is not null, walk.DescentRequested);
                if (actual != expected)
                    throw new InvalidOperationException($"Push trace {scenario} tick {tick}: expected {expected}, got {actual}.");
            }

            if (scenario == 0)
            {
                walk.Tick(DPad.Up);
                if (walk.InRewardRoom)
                    throw new InvalidOperationException("The descent skipped its source handoff.");
                walk.Tick(DPad.Up);
                if (walk.Room != capture.ArrivalRoom || walk.Position != capture.ArrivalPosition ||
                    walk.Facing != capture.ArrivalFacing || !walk.InRewardRoom)
                    throw new InvalidOperationException("The reward entrance differs from the native descent.");
            }

            if (room.Tiles[walk.SourceTile] != 15 || room.Tiles[NativeBlockDestination] != 0)
                throw new InvalidOperationException("The push mutated the immutable entrance collision.");
        }
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static void VerifyPit(string directory)
    {
        using var walkingPack = Open("ages.orwk");
        var (walk, _) = LoadPuzzle(directory, GroundWalking.Read(walkingPack, Game.Ages), new(0x9880, 0x8280));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        (DPad Buttons, int Ticks)[] input =
        [
            (DPad.Right, 26), (DPad.None, 95), (DPad.Right, 12), (DPad.Left, 12), (DPad.None, 8),
        ];
        foreach (var (buttons, ticks) in input)
        for (var tick = 0; tick < ticks; tick++)
        {
            walk.Tick(buttons);
            var (x, y) = walk.Position;
            var pit = walk.Pit;
            hash.AppendData([(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8), (byte)pit.Phase,
                (byte)pit.TicksOverPit, (byte)(pit.Phase == PitPhase.Falling ? pit.FallFrame : 0), (byte)walk.Vitality.Health]);
        }
        var actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        if (actual != "c8db7d20d030ff78d895ecf82a7f0e7a09fcfcaf0a3927e20ebc93dedc233ac4")
            throw new InvalidOperationException($"Ages ordinary pit trace differs: {actual}.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static (StairPuzzleWalk Walk, RoomCollision Collision) LoadPuzzle(string directory, GroundWalking walking,
        WalkingPosition? start = null)
    {
        using var entryPack = Open("ages.orad");
        using var layouts = Open("ages.orly");
        using var warpPack = Open("ages.orwp");
        using var surfacePack = Open("ages.orws");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var entry = entries.MakuPushRoom();
        var layout = LayoutPack.Read(layouts, Game.Ages).Get(entry.Layout);
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, entry);
        var terrain = RoomTerrain.Read(terrainPack, Game.Ages, entry);
        using var scriptsPack = Open("ages.orsc");
        using var objectsPack = Open("ages.orob");
        using var selection = Open("ages.orat");
        var scripts = DungeonScriptCatalog.Read(scriptsPack, Game.Ages);
        var objects = RoomObjectCatalog.Read(objectsPack, Game.Ages);
        var address = new LayoutAddress(4, entry.Layout.Index);
        var dungeon = RoomTilesetCatalog.Read(selection, Game.Ages).AgesRoom(address.Group, address.Index).DungeonIndex;
        var rule = BindStair().Rule;
        if (rule is not { Block: 0x2a, Stair: 0x1a, RevealedTile: 0x45 })
            throw new InvalidDataException("Imported block, stair, and trigger records do not agree.");
        var passage = SideViewStairLink.Find(WarpCatalog.Read(warpPack, Game.Ages), WarpSurfaces.Read(surfacePack, Game.Ages),
            new(4, entry.Layout.Index), rule.Stair, rule.RevealedTile, (byte)(entry.Tileset.DungeonAndCollision >> 4))
            ?? throw new InvalidDataException("Missing native passage.");
        if (passage.ReturnAt(0x28) is not { Tile: 0x1a, Facing: 1 } || passage.ReturnAt(0x88) is not null)
            throw new InvalidDataException("The native exit is confined to the up-left quadrant.");
        var room = new LogicalRoomGround(passage.Source, entry.Tileset, collision, terrain);
        return (new(room, layout, walking, entries.FloorBlocksIn(layout).ToArray(), rule,
            () => BindStair().Script, passage,
            start ?? new(0x9600, 0x2800), (int)ScreenEdge.Right, roomFlags: 0x10), collision);

        BlockStairAdmission BindStair() => objects.BlockStairIn(address, layout, scripts, dungeon)
            ?? throw new InvalidDataException("Missing native stair puzzle binding.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static void VerifyNorth(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var entry = entries.PastMakuInterior(8);
        var north = entry with { Variant = 12 };
        using var walkingPack = Open("ages.orwk");
        using var native = Open("ages-maku-push-north.ornp");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        using var layoutPack = Open("ages.orly");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var reader = new BinaryReader(native);
        if (!reader.ReadBytes(7).AsSpan().SequenceEqual(new byte[] { 0x4f, 0x52, 0x4e, 0x50, 1, 4, 8 }))
            throw new InvalidDataException("Wrong original second-room push proof.");
        var startX = reader.ReadByte();
        var startY = reader.ReadByte();
        var facing = reader.ReadByte();
        var source = reader.ReadByte();
        var destination = reader.ReadByte();
        var length = reader.ReadByte();
        if ((startX, startY, facing, source, destination, length) != (0xb8, 0x58, 0, 0x4b, 0x3b, 89))
            throw new InvalidDataException("Wrong native northbound setup.");

        using var collisionPack = new MemoryStream(reader.ReadBytes(204));
        var layouts = LayoutPack.Read(layoutPack, Game.Ages);
        var layout = layouts.Get(north.Layout);
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        var edges = OverworldEdges.Read(edgePack, Game.Ages);
        var warps = WarpCatalog.Read(warpPack, Game.Ages);
        var ground = new LogicalRoomGround(north.Layout, north.Tileset, RoomCollision.Read(collisionPack, Game.Ages, north),
            RoomTerrain.Read(terrainPack, Game.Ages, entry));
        var movement = new LogicalRoomWalk(walking, edges, warps, _ => null, ground,
            new WalkingPosition((ushort)(startX << 8), (ushort)(startY << 8)));
        movement.EnableGroundEffects(initialFacing: facing);
        movement.EnableFloorBlocks(_ => new(entries.FloorBlocksIn(layout).ToArray()));
        var trace = reader.ReadBytes(length * 13);
        if (native.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(trace)).ToLowerInvariant() !=
            "228e28939cd5657f55440f78fbfe9b6a0764bc82df70371860c558b312c4b0a2")
            throw new InvalidDataException("Wrong original northbound trace.");

        using var samples = new BinaryReader(new MemoryStream(trace));
        for (var tick = 0; tick < length; tick++)
        {
            movement.Tick((DPad)samples.ReadByte());
            var link = Position();
            var block = Position();
            var sourceMetatile = samples.ReadByte();
            var destinationMetatile = samples.ReadByte();
            var sourceCollision = samples.ReadByte();
            var destinationCollision = samples.ReadByte();
            if (movement.Position != link || (movement.MovingBlock?.Position ?? default) != block ||
                movement.ChangedTiles.GetValueOrDefault(source, layout.TileAt(source & 15, source >> 4)) != sourceMetatile ||
                movement.ChangedTiles.GetValueOrDefault(destination, layout.TileAt(destination & 15, destination >> 4)) != destinationMetatile ||
                movement.Collisions[source] != sourceCollision || movement.Collisions[destination] != destinationCollision)
                throw new InvalidOperationException($"Second-room northbound block trace differs on tick {tick}: Link {link} vs {movement.Position}, block {block} vs {movement.MovingBlock}.");
        }
        if (movement.MovingBlock is not null || !movement.ChangedTiles.ContainsKey(destination))
            throw new InvalidOperationException("The same engine did not finish the second room's push.");

        // A block with a native pseudo-enemy trigger must not become an ordinary free push.
        var gated = entries.MakuPushRoom();
        using var objects = Open("ages.orob");
        using var gatedCollision = Open($"ages-collision-{gated.Variant}.orcl");
        using var gatedTerrain = Open($"ages-terrain-{gated.Variant}.ortr");
        var gateLayout = layouts.Get(gated.Layout);
        var gates = RoomObjectCatalog.Read(objects, Game.Ages).BlockGatesIn(gated.Layout).ToArray();
        if (gates is not [{ Tile: 0x2a, ReleaseThreshold: 1 }])
            throw new InvalidDataException("The locked block trigger was not resolved from native objects.");
        var gatedGround = new LogicalRoomGround(gated.Layout, gated.Tileset, RoomCollision.Read(gatedCollision, Game.Ages, gated),
            RoomTerrain.Read(gatedTerrain, Game.Ages, gated));
        var guarded = new LogicalRoomWalk(walking, edges, warps, _ => null, gatedGround, new(0x9600, 0x2800));
        guarded.EnableGroundEffects(initialFacing: 1);
        guarded.EnableFloorBlocks(_ => new(entries.FloorBlocksIn(gateLayout).ToArray(), gates.Select(gate => (int)gate.Tile).ToHashSet()));
        for (var tick = 0; tick < 100; tick++)
            guarded.Tick(DPad.Right);
        if (guarded.MovingBlock is not null || guarded.ChangedTiles.ContainsKey(0x2a) || guarded.Collisions[0x2a] == 0)
            throw new InvalidOperationException("The generic walker bypassed a missing room trigger.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

        WalkingPosition Position()
        {
            var y = samples.ReadUInt16();
            return new WalkingPosition(samples.ReadUInt16(), y);
        }
    }
}
