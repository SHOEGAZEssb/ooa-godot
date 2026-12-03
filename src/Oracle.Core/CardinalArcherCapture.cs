using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original directional actor art and seeded movement of a pair of cardinal archers.</summary>
public sealed class CardinalArcherCapture(byte[][] poses, BodyContact body, Dictionary<ushort, byte[]> traces, byte[] contactTrace, byte[] swordTrace)
{
    public const int Size = 24;
    public const int Frames = 320;
    private const int ActorRecord = 10;
    private const int FrameSize = 2 + 2 * ActorRecord;
    public IReadOnlyList<byte[]> Poses => poses;
    public const int ContactFrames = 18;
    public const int SwordFrames = 64;
    private const int SwordActorRecord = 9;
    private const int SwordFrameSize = 10 + 2 * SwordActorRecord;
    public BodyContact Body => body;
    public ReadOnlySpan<byte> ContactTrace => contactTrace;
    public ReadOnlySpan<byte> Trace(ushort seed) => traces[seed];

    public void Verify(ushort initialSeed, int frame, ushort rng, IReadOnlyList<CardinalArcher> actors)
    {
        if (!traces.TryGetValue(initialSeed, out var trace))
            throw new InvalidDataException($"No native cardinal archer proof for encounter seed ${initialSeed:x4}.");
        var row = trace.AsSpan(frame * FrameSize, FrameSize);
        if (actors.Count != 2 || BinaryPrimitives.ReadUInt16LittleEndian(row) != rng)
            throw new InvalidDataException($"Native archer RNG differs at update {frame + 1}: ${rng:x4} vs ${BinaryPrimitives.ReadUInt16LittleEndian(row):x4}.");
        for (var index = 0; index < actors.Count; index++)
        {
            var native = row.Slice(2 + index * ActorRecord, ActorRecord);
            var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(native[2..]), BinaryPrimitives.ReadUInt16LittleEndian(native));
            var actor = actors[index];
            if (actor.Position != position || actor.State != native[4] || actor.Timer != native[5] ||
                actor.Angle != native[6] || actor.Pose != native[7] || actor.PoseRemaining != native[8] || actor.Decisions != native[9])
                throw new InvalidDataException($"Native archer {index + 1} differs at update {frame + 1}: " +
                    $"position {actor.Position} vs {position}, state {actor.State}/{native[4]}, timer {actor.Timer}/{native[5]}, " +
                    $"heading {actor.Angle}/{native[6]}, pose {actor.Pose}/{native[7]}, pose timer {actor.PoseRemaining}/{native[8]}, " +
                    $"decisions {actor.Decisions}/{native[9]}.");
        }
    }

    public byte SwordInput(int frame) => swordTrace[frame * SwordFrameSize];

    public void VerifySword(int frame, MakuWalk walk)
    {
        var row = swordTrace.AsSpan(frame * SwordFrameSize, SwordFrameSize);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[3..]), BinaryPrimitives.ReadUInt16LittleEndian(row[1..]));
        var count = walk.Archers.Count(actor => actor.Defeat.CountsAsEnemy);
        if (walk.Position != position || walk.Camera != new RoomCamera(row[5], row[6]) ||
            walk.Vitality.Health != row[7] || count != row[8] ||
            walk.Archers.Any(actor => actor.Defeat.Frame is not null) != (row[9] != 0))
            throw new InvalidDataException($"Native archer sword approach differs at update {frame + 1}: Link {walk.Position} expected {position}, " +
                $"health {walk.Vitality.Health}/{row[7]}, enemies {count}/{row[8]}.");
        for (var index = 0; index < walk.Archers.Count; index++)
        {
            var actor = walk.Archers[index];
            var native = row.Slice(10 + index * SwordActorRecord, SwordActorRecord);
            var expected = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(native[7..]), BinaryPrimitives.ReadUInt16LittleEndian(native[5..]));
            if (actor.Visible != (native[0] != 0) || (actor.Visible &&
                (actor.Health != native[1] || actor.KnockbackTicks != native[2] ||
                 actor.Protection != native[3] || actor.KnockbackAngle != native[4] || actor.Position != expected)))
                throw new InvalidDataException($"Native archer sword reaction differs at update {frame + 1}, slot {index + 1}: " +
                    $"health {actor.Health}/{native[1]}, recoil {actor.KnockbackTicks}/{native[2]}, " +
                    $"angle {actor.KnockbackAngle}/{native[4]}, protection {actor.Protection}/{native[3]}, " +
                    $"position {actor.Position} expected {expected}.");
        }
    }

    public static CardinalArcherCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORMB\x03"u8))
            throw new InvalidDataException("Invalid cardinal archer capture.");
        var poses = new byte[8][];
        for (var index = 0; index < poses.Length; index++)
        {
            poses[index] = reader.ReadBytes(Size * Size * 4);
            if (poses[index].Length != Size * Size * 4)
                throw new InvalidDataException("Truncated archer artwork.");
        }
        var body = new BodyContact(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), 0x22, 0x0f);
        var count = reader.ReadByte();
        var traces = new Dictionary<ushort, byte[]>();
        for (var index = 0; index < count; index++)
        {
            var seed = reader.ReadUInt16();
            var frames = reader.ReadBytes(Frames * FrameSize);
            if (frames.Length != Frames * FrameSize || !traces.TryAdd(seed, frames))
                throw new InvalidDataException("Invalid cardinal archer trace.");
        }
        var contact = reader.ReadBytes(2 * ContactFrames * 9);
        var sword = reader.ReadBytes(SwordFrames * SwordFrameSize);
        if (count == 0 || contact.Length != 2 * ContactFrames * 9 || sword.Length != SwordFrames * SwordFrameSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid archer capture size.");
        return new(poses, body, traces, contact, sword);
    }
}
