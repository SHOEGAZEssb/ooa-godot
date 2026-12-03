using System.Security.Cryptography;
using Oracle.Core;

internal static class MakuPushChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuPushRoom();
        using var collisionPack = Open("ages-collision-11.orcl");
        using var walkPack = Open("ages.orwk");
        using var raw = Open("ages-maku-push.orpb");
        using var terrainPack = Open("ages-terrain-11.ortr");
        var terrain = RoomTerrain.Read(terrainPack, Game.Ages, entry);
        var room = RoomCollision.Read(collisionPack, Game.Ages, entry);
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var capture = MakuPushCapture.Read(raw);
        if (capture.Traces.Count != 3)
            throw new InvalidDataException("Missing push input cases.");
        using var art = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var frame in capture.PatchesRgb.Concat(capture.ActorsRgba))
            art.AppendData(frame);
        if (Convert.ToHexString(art.GetHashAndReset()).ToLowerInvariant() !=
            "e1d8d6e2457ebc55dca27b3ff8ea56a515cd7283f78bf8a7995effc18fa4cf29")
            throw new InvalidDataException("Original pushblock/stair pixels differ.");
        for (var scenario = 0; scenario < capture.Traces.Count; scenario++)
        {
            var walk = new MakuPushWalk(walking, room, terrain);
            var samples = capture.Traces[scenario];
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var expected = samples[tick];
                walk.Tick(expected.Keys);
                var actual = new MakuPushSample(expected.Keys, walk.Position, walk.BlockPosition,
                    walk.SourceMetatile, walk.DestinationMetatile, walk.StairMetatile,
                    walk.Collisions[MakuPushWalk.SourceTile], walk.Collisions[MakuPushWalk.DestinationTile],
                    walk.Collisions[MakuPushWalk.StairTile], walk.EnemyGate, walk.RoomFlags,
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

            if (room.Tiles[MakuPushWalk.SourceTile] != 15 || room.Tiles[MakuPushWalk.DestinationTile] != 0)
                throw new InvalidOperationException("The push mutated the immutable entrance collision.");
        }
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static void VerifyPit(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuPushRoom();
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        using var walkingPack = Open("ages.orwk");
        var walk = new MakuPushWalk(GroundWalking.Read(walkingPack, Game.Ages),
            RoomCollision.Read(collisionPack, Game.Ages, entry), RoomTerrain.Read(terrainPack, Game.Ages, entry),
            new WalkingPosition(0x9880, 0x8280));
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

    internal static void VerifyNorth(string directory)
    {
        using var entryPack = File.OpenRead(Path.Combine(directory, "ages.orad"));
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuPushRoom();
        var north = entry with { Layout = new LayoutAddress(4, 8), Variant = 12 };
        using var walkingPack = File.OpenRead(Path.Combine(directory, "ages.orwk"));
        using var native = File.OpenRead(Path.Combine(directory, "ages-maku-push-north.ornp"));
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
        var terrain = new RoomTileState(RoomCollision.Read(collisionPack, Game.Ages, north));
        var movement = new PushBlockGround(GroundWalking.Read(walkingPack, Game.Ages), terrain, north.Layout.Index,
            new WalkingPosition((ushort)(startX << 8), (ushort)(startY << 8)), facing,
            new BlockPushRule(source, ScreenEdge.Up, Floor: 0xa0, Settled: 0x1d));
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
            if (movement.Position != link || (movement.BlockSprite ?? default) != block ||
                terrain.MetatileOr(source, 0x1c) != sourceMetatile ||
                terrain.MetatileOr(destination, 0xa0) != destinationMetatile ||
                terrain.Collisions[source] != sourceCollision || terrain.Collisions[destination] != destinationCollision)
                throw new InvalidOperationException($"Second-room northbound block trace differs on tick {tick}: Link {link} vs {movement.Position}, block {block} vs {movement.BlockSprite}.");
        }
        if (!movement.BlockPlaced)
            throw new InvalidOperationException("The same engine did not finish the second room's push.");

        WalkingPosition Position()
        {
            var y = samples.ReadUInt16();
            return new WalkingPosition(samples.ReadUInt16(), y);
        }
    }
}
