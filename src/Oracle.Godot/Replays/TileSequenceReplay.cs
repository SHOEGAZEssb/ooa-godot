using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Original gate publications, captured interleaved pixels, and effect timing.</summary>
internal sealed class TileSequenceReplay(byte[] frames, byte[][][] art, byte[] tiles, byte[] exit)
{
    internal const int GateFrames = 110;
    internal const int ExitFrames = 120;
    internal const int TotalFrames = GateFrames + ExitFrames;
    private const int RecordSize = 18;
    private const int ExitRecordSize = 11;
    private const int PatchBytes = 16 * 16 * 3;
    private int _sample;
    internal int Step => _sample;
    internal DPad Direction => _sample < GateFrames || Complete ? DPad.None : (DPad)exit[(_sample - GateFrames) * ExitRecordSize];
    internal bool Complete => _sample == TotalFrames;
    internal byte[][][] Art => art;
    internal byte[] Tiles => tiles;

    internal void VerifyTick(MakuWalk walk)
    {
        if (_sample >= GateFrames)
        {
            VerifyExit(walk);
            return;
        }
        if (walk.TileSequence is not { } sequence)
            throw new InvalidDataException("The tile sequence did not start.");
        var row = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        for (var index = 0; index < tiles.Length; index++)
        {
            var tile = tiles[index];
            if (walk.FloorMetatile(tile, 0x8d) != row[index] || walk.MetatileCollision(tile) != row[index + tiles.Length])
                throw new InvalidDataException($"Native tile sequence differs on update {_sample}, tile ${tile:x2}.");
        }
        if ((walk.RoomFlags & sequence.Recipe.CompletionFlag) != row[8] || sequence.Puffs.Count != row[9])
            throw new InvalidDataException($"Native tile sequence effects differ on update {_sample}.");
        for (var index = 0; index < sequence.Puffs.Count; index++)
            if (sequence.Puffs[index] != new WalkingPosition((ushort)(row[11+index*2] << 8), (ushort)(row[10+index*2] << 8)))
                throw new InvalidDataException($"Native tile sequence effect position differs on update {_sample}.");
    }

    private void VerifyExit(MakuWalk walk)
    {
        var row = exit.AsSpan((_sample++ - GateFrames) * ExitRecordSize, ExitRecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(row[3..]);
        if (walk.RoomGroup != row[1] || walk.Room != row[2] || walk.Position != position ||
            walk.Camera != new RoomCamera(row[7], row[8]) || walk.Facing != row[9] || walk.Phase != (MakuWarpPhase)row[10])
            throw new InvalidDataException($"The southern edge differs on update {_sample - GateFrames}: " +
                $"room ${walk.RoomGroup:x2}{walk.Room:x2}, Link {walk.Position} expected {position}, " +
                $"camera {walk.Camera}, facing {walk.Facing}, phase {walk.Phase} vs {(MakuWarpPhase)row[10]}.");
    }

    internal static TileSequenceReplay Read(Stream source, TimedTileRecipe recipe, IEnumerable<byte[]> puffArt)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORGT\x02"u8))
            throw new InvalidDataException("Invalid timed tile proof.");
        var tiles = recipe.Stages.SelectMany(stage => stage.Tiles).Select(tile => tile.Tile).Distinct().Order().ToArray();
        if (tiles.Length != 4 || recipe.Stages.Length != 4)
            throw new InvalidDataException("The gate proof needs four original tiles and stages.");
        var art = recipe.Stages.Select(_ => tiles.Select(_ => reader.ReadBytes(PatchBytes)).ToArray()).ToArray();
        if (art.SelectMany(stage => stage).Any(tile => tile.Length != PatchBytes) || reader.ReadByte() != RoomRevealPuff.Duration)
            throw new InvalidDataException("Invalid timed tile art or smoke duration.");
        foreach (var puff in puffArt)
            if (!reader.ReadBytes(RoomRevealPuff.Size * RoomRevealPuff.Size * 4).AsSpan().SequenceEqual(puff))
                throw new InvalidDataException("The original gate puff differs from the shared reveal puff.");
        var frames = reader.ReadBytes(GateFrames * RecordSize);
        var exit = reader.ReadBytes(ExitFrames * ExitRecordSize);
        if (frames.Length != GateFrames * RecordSize || exit.Length != ExitFrames * ExitRecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid timed tile proof size.");
        return new(frames, art, tiles, exit);
    }
}
