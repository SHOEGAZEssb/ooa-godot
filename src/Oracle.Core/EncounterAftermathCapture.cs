using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original gameplay updates between victory dialogue and released control.</summary>
public sealed class EncounterAftermathCapture
{
    public const int Frames = 324;
    private const int RowBytes = 12;
    private readonly byte[] _data;
    private int _step;

    private EncounterAftermathCapture(byte[] data) => _data = data;

    public bool Complete => _step == Frames;

    public static EncounterAftermathCapture Read(Stream source)
    {
        var data = new byte[5 + Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORRG\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid victory-to-gate capture.");
        return new EncounterAftermathCapture(data);
    }

    public void VerifyTick(MakuWalk walk)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[2..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row));
        var scripted = walk.Aftermath?.ScriptedWalkActive == true ? 8 : 0;
        var locked = walk.Aftermath?.LocksControl == true ? 1 : 0;
        var gate = walk.TileSequence is { Complete: false } ? 1 : 0;
        var text = walk.EncounterText is { } line ? (byte)line : 0;
        if (walk.Position != position || scripted != row[4] || walk.Facing != row[5] ||
            locked != row[6] || gate != row[7] || walk.RoomFlags != row[8] || text != row[9] ||
            walk.PastTreeState != row[10] || walk.PastAdviceText != row[11])
            throw new InvalidDataException($"Native aftermath update {_step}: position {walk.Position}/{position}, " +
                $"scripted {scripted}/{row[4]}, facing {walk.Facing}/{row[5]}, lock {locked}/{row[6]}, gate {gate}/{row[7]}, " +
                $"flag {walk.RoomFlags:x2}/{row[8]:x2}, text {text:x2}/{row[9]:x2}, " +
                $"story {walk.PastTreeState}/{row[10]}, advice {walk.PastAdviceText:x2}/{row[11]:x2}.");
    }
}
