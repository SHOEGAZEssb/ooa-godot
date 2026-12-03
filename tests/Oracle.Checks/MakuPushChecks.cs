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
        var room = RoomCollision.Read(collisionPack, Game.Ages, entry);
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var capture = MakuPushCapture.Read(raw);
        if (capture.Traces.Count != 3)
            throw new InvalidDataException("Missing push input cases.");
        using var art = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var frame in capture.PatchesRgb.Concat(capture.ActorsRgba))
            art.AppendData(frame);
        if (Convert.ToHexString(art.GetHashAndReset()).ToLowerInvariant() !=
            "d68e9d1ba5fb08996ba44d38d87cde5be83b9cc9588543b1bc16f82925b0c6ef")
            throw new InvalidDataException("Original pushblock/stair pixels differ.");
        for (var scenario = 0; scenario < capture.Traces.Count; scenario++)
        {
            var walk = new MakuPushWalk(walking, room);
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
}
