namespace Oracle.Core;

/// <summary>An imported actor handoff from the entry script to the shared follower queue.</summary>
public readonly record struct RoomFollowerCue(byte X, byte Y, byte Facing, byte Duration, short StepY)
{
    public string ArtworkKey(LayoutAddress room) => $"{room.Group:x2}{room.Index:x2}-{Y:x2}{X:x2}";
}

/// <summary>An effect scheduled on the same cue clock as an arriving cast.</summary>
public readonly record struct RoomCastSound(ushort Update, byte Command);

/// <summary>A sourced one-time room-entry scene with a player path and a dialogue gate.</summary>
public readonly record struct RoomArrivalCue(LayoutAddress Room, byte DoneFlag, byte EntryDelay, byte TargetX,
    byte TargetY, ushort SpeechDelay, ushort Text, byte DismissDelay, RoomFollowerCue? Follower = null, byte CastCue = 0,
    IReadOnlyList<RoomCastSound>? CastSounds = null)
{
    internal SceneProgram Program()
    {
        var commands = new List<SceneInstruction>
        {
            new(SceneOp.WaitFrames, Value: EntryDelay),
            new(SceneOp.WalkAxisPath),
            new(SceneOp.WaitFrames, Value: SpeechDelay),
            new(SceneOp.ShowText, Value: Text),
            new(SceneOp.WaitFrames, Value: DismissDelay),
        };
        if (Follower is not null)
            commands.Add(new(SceneOp.WalkAxisPath, Value: 1));
        commands.Add(new(SceneOp.ApplyEffect, Value: DoneFlag, Effect: SceneEffect.SetRoomFlag));
        if (Follower is not null)
            commands.Add(new(SceneOp.ApplyEffect, Effect: SceneEffect.BeginFollowing));
        commands.Add(new(SceneOp.End));
        return new([.. commands]);
    }

    public static RoomArrivalCue[] Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORAR"u8))
            throw new InvalidDataException("Invalid entry-scene catalog.");
        var version = reader.ReadByte();
        if (version is not (1 or 2 or 3 or 4) || reader.ReadByte() != (byte)game)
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
            if (version >= 2 && reader.ReadBoolean())
            {
                var follower = new RoomFollowerCue(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                    reader.ReadByte(), reader.ReadInt16());
                if (follower.X >= 160 || follower.Y >= 128 || follower.Facing > 3 || follower.Duration == 0 ||
                    follower.StepY is 0 or < -0x200 or > 0x200)
                    throw new InvalidDataException("Invalid arrival follower movement.");
                cue = cue with { Follower = follower };
            }
            if (version >= 3)
                cue = cue with { CastCue = reader.ReadByte() };
            if (version >= 4)
            {
                var count = reader.ReadByte();
                if (count > 32 || (count != 0 && cue.CastCue == 0))
                    throw new InvalidDataException("Invalid entry-scene sound timeline.");
                if (count != 0)
                {
                    var sounds = new RoomCastSound[count];
                    for (var sound = 0; sound < count; sound++)
                    {
                        var update = reader.ReadUInt16();
                        var command = reader.ReadByte();
                        if (command is < NativeSoundClip.FirstEffect or >= 0xf0 ||
                            (sound != 0 && sounds[sound - 1].Update > update))
                            throw new InvalidDataException("Invalid entry-scene sound cue.");
                        sounds[sound] = new(update, command);
                    }
                    cue = cue with { CastSounds = sounds };
                }
            }
            result[index] = cue;
        }
        if (reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected entry-scene data.");
        return result;
    }
}
