using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original uninterrupted gameplay after the verified cutscene handoff.</summary>
public sealed class ContinuousRescueCapture
{
    public const int Frames = 744;
    private const int RowBytes = 45;
    private readonly byte[] _data;
    private int _step;

    private ContinuousRescueCapture(byte[] data) => _data = data;

    public bool Complete => _step == Frames;
    public byte Input => _data[5 + _step * RowBytes];

    public static ContinuousRescueCapture Read(Stream source)
    {
        var data = new byte[5 + Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORRC\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid continuous rescue capture.");
        return new ContinuousRescueCapture(data);
    }

    public void VerifyTick(MakuWalk walk)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var position = Position(row[4..]);
        var text = BinaryPrimitives.ReadUInt16LittleEndian(row[23..]);
        var storyFlags = (walk.HasStoryFlag(0x12) ? 1 : 0) | (walk.HasStoryFlag(0x3f) ? 2 : 0);
        if (walk.RoomGroup != row[1] || walk.Room != row[2] || (byte)walk.Phase != row[3] ||
            walk.Position != position || walk.Camera != new RoomCamera(row[8], row[9]) || walk.Facing != row[10] ||
            walk.Vitality.Health != row[11] || walk.ActiveArchers != row[16] || walk.TransitionsLocked != (row[18] != 0) ||
            walk.PastTreeState != row[20] || walk.PastAdviceText != row[21] || storyFlags != row[22] || (walk.EncounterText ?? 0) != text)
            throw new InvalidDataException($"Continuous rescue update {_step + 381}: " +
                $"room {walk.RoomGroup:x2}{walk.Room:x2}/{row[1]:x2}{row[2]:x2}, position {walk.Position}/{position}, " +
                $"phase {(byte)walk.Phase}/{row[3]}, facing {walk.Facing}/{row[10]}, HP {walk.Vitality.Health}/{row[11]}, " +
                $"count {walk.ActiveArchers}/{row[16]}, lock {walk.TransitionsLocked}/{row[18]}, " +
                $"story {walk.PastTreeState}/{row[20]}, advice {walk.PastAdviceText:x2}/{row[21]:x2}, flags {storyFlags}/{row[22]}, " +
                $"text {walk.EncounterText:x4}/{text:x4}.");

        if (walk.Phase == MakuWarpPhase.Walking && walk.Room == MakuWalk.TreeRoom)
        {
            var rng = BinaryPrimitives.ReadUInt16LittleEndian(row[25..]);
            if (walk.Vitality.PendingDamage != row[12] || walk.Vitality.Invulnerability != Math.Abs((int)unchecked((sbyte)row[13])) ||
                (walk.Vitality.Knockback != 0 && walk.Vitality.KnockbackAngle != row[14]) ||
                walk.Vitality.Knockback != row[15] || (walk.Restrictions != LinkRestrictions.None) != (row[17] != 0) ||
                walk.RoomFlags != row[19] || walk.RoomRandomState != rng)
                throw new InvalidDataException($"Continuous rescue update {_step + 381}: " +
                    $"damage {walk.Vitality.PendingDamage}/{row[12]}, protection {walk.Vitality.Invulnerability}/{row[13]}, " +
                    $"recoil {walk.Vitality.Knockback}/{row[15]}, flags {walk.RoomFlags:x2}/{row[19]:x2}, " +
                    $"RNG {walk.RoomRandomState:x4}/{rng:x4}, controls {walk.Restrictions}/{row[17]}.");
            for (var index = 0; index < walk.Archers.Count; index++)
            {
                var actor = walk.Archers[index];
                var native = row.Slice(27 + 9 * index, 9);
                var target = Position(native[5..]);
                if (actor.Visible != (native[0] != 0) || (actor.Visible &&
                    (actor.Health != native[1] || actor.KnockbackTicks != native[2] ||
                     actor.Protection != native[3] || actor.KnockbackAngle != native[4] || actor.Position != target)))
                    throw new InvalidDataException($"Continuous rescue update {_step + 381}, actor {index + 1}: " +
                        $"position {actor.Position}/{target}, health {actor.Health}/{native[1]}, " +
                        $"recoil {actor.KnockbackTicks}/{native[2]}, protection {actor.Protection}/{native[3]}.");
            }
        }
    }

    public void VerifyTick(LogicalRoomWalk walk)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var position = Position(row[4..]);
        var text = BinaryPrimitives.ReadUInt16LittleEndian(row[23..]);
        var address = walk.Room.Address;
        var count = walk.EncounterArchers.Count(actor => actor.Defeat.CountsAsEnemy);
        var story = 1 + walk.EncounterStoryAdvances;
        var flags = (walk.HasStoryFlag(0x12) ? 1 : 0) | (walk.HasStoryFlag(0x3f) ? 2 : 0);
        if (address != new LayoutAddress(row[1], row[2]) || walk.EdgeWarpProofPhase != row[3] || walk.Position != position || walk.Facing != row[10] ||
            walk.Vitality.Health != row[11] || count != row[16] || walk.EncounterTransitionsLocked != (row[18] != 0) ||
            story != row[20] || walk.EncounterMapAdvice != row[21] || flags != row[22] || (walk.EncounterText ?? 0) != text)
            throw new InvalidDataException($"Logical rescue update {_step + 381}: " +
                $"room {address}/{row[1]:x2}{row[2]:x2}, position {walk.Position}/{position}, " +
                $"phase {walk.EdgeWarpProofPhase}/{row[3]}, facing {walk.Facing}/{row[10]}, HP {walk.Vitality.Health}/{row[11]}, count {count}/{row[16]}, " +
                $"lock {walk.EncounterTransitionsLocked}/{row[18]}, story {story}/{row[20]}, " +
                $"advice {walk.EncounterMapAdvice:x2}/{row[21]:x2}, flags {flags}/{row[22]}, text {walk.EncounterText:x4}/{text:x4}.");

        if (row[3] != 0 || address != new LayoutAddress(1, 0x38))
            return;

        var rng = BinaryPrimitives.ReadUInt16LittleEndian(row[25..]);
        if (walk.Vitality.PendingDamage != row[12] || walk.Vitality.Invulnerability != Math.Abs((int)unchecked((sbyte)row[13])) ||
            (walk.Vitality.Knockback != 0 && walk.Vitality.KnockbackAngle != row[14]) ||
            walk.Vitality.Knockback != row[15] || (walk.Restrictions != LinkRestrictions.None) != (row[17] != 0) ||
            walk.RoomFlags != row[19] || walk.EncounterRandomState != rng)
            throw new InvalidDataException($"Logical rescue update {_step + 381}: " +
                $"damage {walk.Vitality.PendingDamage}/{row[12]}, protection {walk.Vitality.Invulnerability}/{row[13]}, " +
                $"recoil {walk.Vitality.Knockback}/{row[15]}, flags {walk.RoomFlags:x2}/{row[19]:x2}, " +
                $"RNG {walk.EncounterRandomState:x4}/{rng:x4}, controls {walk.Restrictions}/{row[17]}.");
        for (var index = 0; index < walk.EncounterArchers.Count; index++)
        {
            var actor = walk.EncounterArchers[index];
            var native = row.Slice(27 + 9 * index, 9);
            var expected = Position(native[5..]);
            if (actor.Visible != (native[0] != 0) || actor.Visible &&
                (actor.Health != native[1] || actor.KnockbackTicks != native[2] ||
                    actor.Protection != native[3] || actor.KnockbackAngle != native[4] || actor.Position != expected))
                throw new InvalidDataException($"Logical rescue update {_step + 381}, actor {index + 1}: " +
                    $"position {actor.Position}/{expected}, HP {actor.Health}/{native[1]}, " +
                    $"recoil {actor.KnockbackTicks}/{native[2]}, protection {actor.Protection}/{native[3]}.");
        }
    }

    private static WalkingPosition Position(ReadOnlySpan<byte> row)
        => new(BinaryPrimitives.ReadUInt16LittleEndian(row[2..]), BinaryPrimitives.ReadUInt16LittleEndian(row));
}
