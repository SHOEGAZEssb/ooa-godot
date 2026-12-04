using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original movement and ordinary NPC response after a room is revisited.</summary>
public sealed class RoomRevisitCapture
{
    public const int Frames = 115;
    private const int RowBytes = 15;
    private readonly byte[] _data;
    private int _step;

    private RoomRevisitCapture(byte[] data) => _data = data;

    public bool Complete => _step == Frames;
    public DPad Direction => (DPad)(_data[5 + _step * RowBytes] & 0xf0);
    public bool Confirm => (_data[5 + _step * RowBytes] & 1) != 0;

    public static RoomRevisitCapture Read(Stream source)
    {
        var data = new byte[5 + Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORRV\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid room revisit capture.");
        return new RoomRevisitCapture(data);
    }

    public void VerifyTick(MakuWalk walk, ushort text, byte gateFlag)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row[4..]));
        var expectedText = BinaryPrimitives.ReadUInt16LittleEndian(row[13..]);
        if (walk.RoomGroup != row[1] || walk.Room != row[2] || (byte)walk.Phase != row[3] || walk.Position != position ||
            walk.Camera != new RoomCamera(row[8], row[9]) || walk.Facing != row[10] ||
            (walk.RoomFlags & gateFlag) != (row[11] & gateFlag) || walk.ActiveArchers + walk.EnemyCount != row[12] ||
            walk.Opening is not null || walk.Departure is not null || text != expectedText)
            throw new InvalidDataException($"Native revisit update {_step}: room {walk.RoomGroup:x2}{walk.Room:x2}/{row[1]:x2}{row[2]:x2}, " +
                $"position {walk.Position}/{position}, phase {(byte)walk.Phase}/{row[3]}, flags {walk.RoomFlags:x2}/{row[11]:x2}, " +
                $"facing {walk.Facing}/{row[10]}, text {text:x4}/{expectedText:x4}.");
    }

    public void VerifyTick(LogicalRoomWalk walk)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row[4..]));
        var expectedText = BinaryPrimitives.ReadUInt16LittleEndian(row[13..]);
        var text = walk.NpcText is { } box ? walk.Npcs.Single(npc => ReferenceEquals(npc.Box, box)).Placement.Text : 0;
        var flags = walk.RoomFlags;
        if (walk.Room.Address != new LayoutAddress(row[1], row[2]) || walk.EdgeWarpProofPhase != row[3] ||
            walk.Position != position || walk.Facing != row[10] || (flags & 0x80) != (row[11] & 0x80) ||
            walk.EncounterArchers.Count != 0 || walk.OpeningEncounter is not null || walk.EncounterObserver is not null ||
            walk.EncounterText is not null || text != expectedText)
            throw new InvalidDataException($"Logical revisit update {_step}: room {walk.Room.Address}/{row[1]:x2}{row[2]:x2}, " +
                $"position {walk.Position}/{position}, phase {walk.EdgeWarpProofPhase}/{row[3]}, flags {flags:x2}/{row[11]:x2}, " +
                $"facing {walk.Facing}/{row[10]}, text {text:x4}/{expectedText:x4}.");
        if (Complete && (!walk.Collisions[0x73..0x77].SequenceEqual(new byte[4]) ||
            !Enumerable.Range(0x73, 4).All(tile => walk.ChangedTiles.GetValueOrDefault(tile) == 0xf9)))
            throw new InvalidDataException("The saved gate did not restore its four native open tiles.");
    }
}
