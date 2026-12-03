using Oracle.Core;

namespace Oracle.Desktop;

internal sealed class GroundTreasureReplay(byte[] frames)
{
    internal const int CombatPrefix = 188;
    internal const int WalkFrames = 387;
    private const int RecordSize = 11;
    private int _sample;
    internal bool Complete => _sample == WalkFrames;
    internal DPad Input => Complete ? DPad.None : (DPad)frames[_sample * RecordSize];

    internal void VerifyTick(MakuWalk walk)
    {
        var native = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(native[1..]);
        var camera = new RoomCamera(native[5], native[6]);
        if (walk.Room != 6 || walk.Position != position || walk.Camera != camera ||
            walk.HeartPieces != native[7] || walk.RoomTreasure is not { } treasure ||
            treasure.RoomFlags != native[8] || treasure.TextRequested != (native[9] != 0) || treasure.State != native[10])
            throw new InvalidDataException($"Native heart route differs at step {_sample}: Link {walk.Position} expected {position}, " +
                $"camera {walk.Camera} vs {camera}, pieces {walk.HeartPieces} vs {native[7]}, " +
                $"pickup {walk.RoomTreasure?.State} vs {native[10]}.");
    }

    internal static GroundTreasureReplay Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        var header = reader.ReadBytes(5);
        var frames = reader.ReadBytes(WalkFrames * RecordSize);
        if (!header.AsSpan().SequenceEqual("ORHR\x01"u8) || frames.Length != WalkFrames * RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid ground treasure route.");
        return new(frames);
    }
}
