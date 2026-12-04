namespace Oracle.Core;

/// <summary>A sourced one-time room-entry scene with a player path and a dialogue gate.</summary>
public readonly record struct RoomArrivalCue(LayoutAddress Room, byte DoneFlag, byte EntryDelay, byte TargetX,
    byte TargetY, ushort SpeechDelay, ushort Text, byte DismissDelay)
{
    internal SceneProgram Program() => new(
        new(SceneOp.WaitFrames, Value: EntryDelay),
        new(SceneOp.WalkAxisPath),
        new(SceneOp.WaitFrames, Value: SpeechDelay),
        new(SceneOp.ShowText, Value: Text),
        new(SceneOp.WaitFrames, Value: DismissDelay),
        new(SceneOp.ApplyEffect, Value: DoneFlag, Effect: SceneEffect.SetRoomFlag),
        new(SceneOp.End));

    public static RoomArrivalCue[] Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORAR\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid entry-scene catalog.");
        var result = new RoomArrivalCue[reader.ReadByte()];
        for (var index = 0; index < result.Length; index++)
        {
            var room = new LayoutAddress(reader.ReadByte(), reader.ReadByte());
            var cue = new RoomArrivalCue(room, reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                reader.ReadByte(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadByte());
            if (room.Group > 3 || cue.DoneFlag == 0 || cue.EntryDelay == 0 || cue.TargetX >= 160 || cue.TargetY >= 128 ||
                cue.SpeechDelay == 0 || cue.Text == 0 || cue.DismissDelay == 0)
                throw new InvalidDataException("Invalid entry-scene geometry or script.");
            result[index] = cue;
        }
        if (reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected entry-scene data.");
        return result;
    }
}
