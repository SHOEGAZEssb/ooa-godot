using Oracle.Core;

namespace Oracle.Desktop;

internal sealed class NpcTalkReplay(byte[] frames)
{
    private const int RecordSize = 9;
    private int _sample;
    internal int Duration => frames.Length / RecordSize;
    internal bool Complete => _sample == Duration;
    private byte Buttons => Complete ? (byte)0 : frames[_sample * RecordSize];
    internal DPad Direction => (DPad)(Buttons & 0xf0);
    internal bool Confirm => (Buttons & 1) != 0;

    internal void VerifyTick(MakuWalk walk, bool opened)
    {
        var row = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(row[1..]);
        if (walk.Position != position || walk.Camera != new RoomCamera(row[5], row[6]) ||
            walk.Facing != row[7] || opened != (row[8] != 0))
            throw new InvalidDataException($"Native NPC approach differs at update {_sample}: Link {walk.Position} expected {position}, " +
                $"facing {walk.Facing} vs {row[7]}, opened {opened} vs {row[8] != 0}.");
    }

    internal static NpcTalkReplay Read(Stream source)
    {
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        var bytes = buffer.ToArray();
        if (bytes.Length <= 5 || bytes.Length > 5 + 512 * RecordSize ||
            !bytes.AsSpan(0, 5).SequenceEqual("ORNT\x01"u8) || (bytes.Length - 5) % RecordSize != 0)
            throw new InvalidDataException("Invalid ordinary NPC approach proof.");
        return new(bytes[5..]);
    }
}
