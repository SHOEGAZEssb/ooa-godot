using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Connected native fight, ordinary block gate, and east scroll reference.</summary>
internal sealed class StalfosEastReplay(byte[] frames, byte[] scroll)
{
    internal const int WalkFrames = 350;
    internal static readonly int Duration = WalkFrames + DungeonScroll.DurationFor(ScreenEdge.Right);
    private const int RecordSize = 32;
    private const int ActorRecordSize = 9;
    private int _sample;
    private int _scrollSample;
    internal int WalkStep => _sample;
    internal bool Complete => _scrollSample == Duration - WalkFrames;
    internal byte Buttons => _sample < WalkFrames ? frames[_sample * RecordSize] : (byte)0;

    internal void VerifyTick(MakuWalk walk, MakuWarpPhase previous)
    {
        if (previous == MakuWarpPhase.Scrolling)
        {
            NativeDungeonScrollTrace.Verify(scroll, _scrollSample++, walk);
            if (Complete && (walk.Room != 7 || walk.Vitality.Health != 10))
                throw new InvalidDataException("Stalfos east replay failed to arrive with native health.");
            return;
        }

        var row = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(row[1..]);
        var camera = new RoomCamera(row[5], row[6]);
        if (walk.Room != 6 || (walk.Phase == MakuWarpPhase.Scrolling) != (_sample == WalkFrames) ||
            walk.Position != position || walk.Camera != camera || walk.Vitality.Health != row[7] ||
            walk.DefeatedEnemySlots != row[13] || walk.EnemyCount != row[8] || walk.FloorMetatile(0x7a, 0x1c) != row[9] ||
            walk.FloorMetatile(0x8e, 0x79) != row[10] || walk.MetatileCollision(0x8e) != row[11] ||
            walk.Stalfos.Any(actor => actor.Defeat.Frame is not null) != (row[12] != 0))
            throw new InvalidDataException($"Native Stalfos east route differs at step {_sample}: Link {walk.Position} expected {position}, " +
                $"camera {walk.Camera} vs {camera}, health {walk.Vitality.Health} vs {row[7]}, count {walk.EnemyCount} vs {row[8]}, memory {walk.DefeatedEnemySlots:x2} vs {row[13]:x2}, " +
                $"block {walk.FloorMetatile(0x7a, 0x1c):x2} vs {row[9]:x2}, east door {walk.FloorMetatile(0x8e, 0x79):x2}/" +
                $"{walk.MetatileCollision(0x8e):x2} vs {row[10]:x2}/{row[11]:x2}, phase {walk.Phase}.");
        for (var index = 0; index < walk.Stalfos.Count; index++)
        {
            var actor = walk.Stalfos[index];
            var expected = row.Slice(14 + index * ActorRecordSize, ActorRecordSize);
            var expectedPosition = NativeDungeonScrollTrace.ReadPosition(expected[5..]);
            if (actor.Visible != (expected[0] != 0) || (actor.Visible &&
                (actor.Health != expected[1] || actor.KnockbackTicks != expected[2] || actor.Protection != expected[3] ||
                 actor.KnockbackAngle != expected[4] || actor.Position != expectedPosition)))
                throw new InvalidDataException($"Native Stalfos slot {index + 1} differs at step {_sample}: " +
                    $"position {actor.Position} vs {expectedPosition}, health {actor.Health} vs {expected[1]}, " +
                    $"recoil {actor.KnockbackTicks} vs {expected[2]}, protection {actor.Protection} vs {expected[3]}, " +
                    $"angle {actor.KnockbackAngle} vs {expected[4]}, visible {actor.Visible} vs {expected[0] != 0}.");
        }
    }

    internal static StalfosEastReplay Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSE\x01"u8))
            throw new InvalidDataException("Invalid Stalfos east proof.");
        var frames = reader.ReadBytes(WalkFrames * RecordSize);
        var scroll = reader.ReadBytes((Duration - WalkFrames) * NativeDungeonScrollTrace.RecordSize);
        if (frames.Length != WalkFrames * RecordSize ||
            scroll.Length != (Duration - WalkFrames) * NativeDungeonScrollTrace.RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Stalfos east proof size.");
        return new(frames, scroll);
    }
}
