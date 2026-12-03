namespace Oracle.Core;

/// <summary>Native fixed-position Keese poses and a deterministic room trace.</summary>
public sealed record FixedKeeseCapture(ushort Seed, int Count, int Frames, byte[][] Poses, byte[] Trace, BodyContact Contact, byte[] ContactTrace, byte[] DefeatTrace, byte[] RoomMemoryTrace)
{
    public static FixedKeeseCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!ReadBytes(5).AsSpan().SequenceEqual("ORFK\u0004"u8))
            throw new InvalidDataException("Invalid fixed Keese capture.");
        var seed = reader.ReadUInt16();
        var count = reader.ReadByte();
        var frames = reader.ReadUInt16();
        if (count is 0 or > 8 || frames is 0 or > 1024)
            throw new InvalidDataException("Invalid fixed Keese trace size.");
        const int rgbaBytes = KeeseArtwork.Size * KeeseArtwork.Size * 4;
        var poses = new[] { ReadBytes(rgbaBytes), ReadBytes(rgbaBytes) };
        var trace = ReadBytes(frames * (2 + 9 * count));
        var profile = ReadBytes(5);
        var contact = new BodyContact(profile[0], profile[1], profile[2], profile[3], profile[4]);
        var contactTrace = ReadBytes(2 * 18 * 9);
        var defeatTrace = ReadBytes(60 * 11);
        var memoryTrace = ReadBytes(22);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected fixed Keese capture data.");
        return new(seed, count, frames, poses, trace, contact, contactTrace, defeatTrace, memoryTrace);

        byte[] ReadBytes(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated fixed Keese capture.");
        }
    }

    /// <summary>Compare one native update of all actors in slot and RNG order.</summary>
    public void Verify(int frame, KeeseFlock flock, OracleRandom random)
    {
        if (frame < 0 || frame >= Frames || flock.Actors.Count != Count)
            throw new ArgumentOutOfRangeException(nameof(frame));
        var rowSize = 2 + 9 * Count;
        var expected = Trace.AsSpan(frame * rowSize, rowSize);
        if (random.State != (expected[0] | expected[1] << 8))
            throw new InvalidDataException($"Fixed Keese RNG diverged at frame {frame}.");
        for (var index = 0; index < Count; index++)
        {
            var actor = flock.Actors[index];
            var (x, y) = actor.Position;
            ReadOnlySpan<byte> actual = [(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                (byte)actor.State, (byte)actor.Timer, (byte)actor.Angle, (byte)actor.Pose,
                (byte)actor.PoseTimer];
            var sample = expected.Slice(2 + index * 9, 9);
            if (!actual.SequenceEqual(sample))
                throw new InvalidDataException($"Keese {index} at frame {frame}: native {Convert.ToHexString(sample)}, rewrite {Convert.ToHexString(actual)}.");
        }
    }
}
