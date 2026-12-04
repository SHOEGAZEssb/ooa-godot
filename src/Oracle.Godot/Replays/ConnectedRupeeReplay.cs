using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Original approaches, staircase handoffs, side-view pickup, and return.</summary>
internal sealed class ConnectedRupeeReplay(byte[] frames)
{
    internal const int Duration = 526;
    private const int RecordSize = 14;
    private int _sample;
    internal bool Complete => _sample == Duration;
    internal DPad Input => (DPad)frames[_sample * RecordSize];

    internal void VerifyTick(MakuWalk walk)
    {
        var native = frames.AsSpan(_sample++ * RecordSize, RecordSize);
        var position = NativeDungeonScrollTrace.ReadPosition(native[3..]);
        var bcd = native[10];
        var rupees = (bcd >> 4) * 10 + (bcd & 15);
        var rewardRoom = walk.SideRoomAddress ?? throw new InvalidDataException("Missing the native side room.");
        var rewardFlags = walk.RoomFlagsAt(rewardRoom);
        if (walk.VisibleRoom != native[2] || walk.RoomGroup != native[1] ||
            walk.Position != position || walk.Camera != new RoomCamera(native[7], native[8]) ||
            walk.Facing != native[9] || walk.Rupees != rupees || rewardFlags != native[11] ||
            (walk.SideRewardText?.IsOpen == true) != (native[12] != 0) || walk.StairPuzzleSolved != (native[13] != 0))
            throw new InvalidDataException($"Native connected Rupee route differs at step {_sample}: " +
                $"room ${walk.RoomGroup:x2}{walk.VisibleRoom:x2}, Link {walk.Position} expected {position}, " +
                $"camera {walk.Camera}, facing {walk.Facing}, rupees {walk.Rupees}, proof={Convert.ToHexString(native)}.");
    }

    internal static ConnectedRupeeReplay Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORRR\x01"u8))
            throw new InvalidDataException("Invalid connected Rupee proof.");
        var frames = reader.ReadBytes(Duration * RecordSize);
        if (frames.Length != Duration * RecordSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid connected Rupee proof size.");
        return new ConnectedRupeeReplay(frames);
    }
}
