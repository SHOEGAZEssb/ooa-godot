using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original walking poses and seeded motion samples for ordinary Stalfos.</summary>
public sealed class StalfosCapture
{
    public const int SpriteSize = 24;
    public const int Frames = 256;
    public const int ContactFrames = 18;
    private const int ActorBytes = 9;
    private const int RecordBytes = 2 + 2 * ActorBytes;
    private readonly Dictionary<ushort, byte[]> _traces;
    public IReadOnlyList<byte[]> Poses { get; }
    public BodyContact Contact { get; }
    public byte[] ContactTrace { get; }

    private StalfosCapture(byte[][] poses, Dictionary<ushort, byte[]> traces, BodyContact contact, byte[] contactTrace)
        => (Poses, _traces, Contact, ContactTrace) = (poses, traces, contact, contactTrace);

    public ReadOnlySpan<byte> Trace(ushort seed) => _traces.TryGetValue(seed, out var trace)
        ? trace : throw new InvalidDataException($"No native Stalfos proof for seed ${seed:x4}.");

    public void VerifyFrame(ushort startingSeed, int frame, ushort rng, IReadOnlyList<Stalfos> actors)
    {
        if (actors.Count != 2)
            throw new InvalidDataException("The original encounter needs two actors.");
        var native = Trace(startingSeed).Slice(frame * RecordBytes, RecordBytes);
        var expectedRng = BinaryPrimitives.ReadUInt16LittleEndian(native);
        if (rng != expectedRng)
            throw new InvalidDataException($"Stalfos RNG differed at {frame + 1}: ${rng:x4}, expected ${expectedRng:x4}.");
        for (var index = 0; index < actors.Count; index++)
        {
            var sample = native.Slice(2 + index * ActorBytes, ActorBytes);
            var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(sample[5..]),
                BinaryPrimitives.ReadUInt16LittleEndian(sample[3..]));
            var actor = actors[index];
            if (actor.Position != position || actor.State != sample[0] || actor.Timer != sample[1] ||
                actor.Angle != sample[2] || actor.Pose != sample[7] || actor.PoseRemaining != sample[8])
                throw new InvalidDataException($"Stalfos {index + 1} differed at {frame + 1}: angle {actor.Angle}, " +
                    $"position {actor.Position}, timer {actor.Timer}, pose {actor.Pose}/{actor.PoseRemaining}; proof={Convert.ToHexString(sample)}.");
        }
    }

    public static StalfosCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORST\x02"u8))
            throw new InvalidDataException("Invalid ordinary Stalfos capture.");
        var poses = new byte[2][];
        for (var index = 0; index < poses.Length; index++)
            poses[index] = Read(SpriteSize * SpriteSize * 4);
        var traces = new Dictionary<ushort, byte[]>();
        for (var index = 0; index < 2; index++)
        {
            var seed = BinaryPrimitives.ReadUInt16LittleEndian(Read(2));
            if (!traces.TryAdd(seed, Read(Frames * RecordBytes)))
                throw new InvalidDataException("Duplicate Stalfos trace seed.");
        }
        var body = Read(3);
        var contact = Read(2 * ContactFrames * 9);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Stalfos capture.");
        return new StalfosCapture(poses, traces, new BodyContact(body[0], body[1], body[2], contact[6], contact[8]), contact);

        byte[] Read(int size)
        {
            var bytes = reader.ReadBytes(size);
            return bytes.Length == size ? bytes : throw new InvalidDataException("Truncated Stalfos capture.");
        }
    }
}
