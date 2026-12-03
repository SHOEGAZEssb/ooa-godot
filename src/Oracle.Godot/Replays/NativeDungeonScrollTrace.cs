using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Desktop;

internal static class NativeDungeonScrollTrace
{
    internal const int RecordSize = 9;

    internal static WalkingPosition ReadPosition(ReadOnlySpan<byte> native)
        => new(BinaryPrimitives.ReadUInt16LittleEndian(native[2..]), BinaryPrimitives.ReadUInt16LittleEndian(native));

    internal static void Verify(ReadOnlySpan<byte> frames, int sample, MakuWalk walk)
    {
        var native = frames.Slice(sample * RecordSize, RecordSize);
        var phase = native[7] == 2 ? MakuWarpPhase.Walking : MakuWarpPhase.Scrolling;
        var link = ReadPosition(native);
        if (walk.Position != link || unchecked((byte)walk.Camera.X) != native[4] ||
            unchecked((byte)walk.Camera.Y) != native[5] || walk.Phase != phase)
            throw new InvalidDataException($"Native scroll differs at update {sample + 1}: expected {link}, " +
                $"camera ({native[4]}, {native[5]}), got {walk.Position}, {walk.Camera}.");
    }
}
