namespace Oracle.Core;

/// <summary>Room-local actor placements, gated by the same room flag as their native spawner.</summary>
public sealed class RoomNpcSpawnCatalog
{
    private readonly Dictionary<LayoutAddress, (byte HiddenFlag, byte RequiredFlag, bool RetainsCues, NpcTalkPlacement[] Cast)> _rooms = [];

    public bool RetainsCues(LayoutAddress room) => _rooms.TryGetValue(room, out var cast) && cast.RetainsCues;

    public IEnumerable<NpcTalkPlacement> In(LayoutAddress room, byte roomFlags)
    {
        if (!_rooms.TryGetValue(room, out var cast) || (roomFlags & cast.HiddenFlag) != 0 ||
            (roomFlags & cast.RequiredFlag) != cast.RequiredFlag)
            yield break;
        foreach (var actor in cast.Cast)
        {
            var done = actor.CueDialogue?.Motion?.DoneRoomFlag ?? 0;
            yield return (roomFlags & done) != 0 ? actor with { CueAlreadyMoved = true } : actor;
        }
    }

    public static RoomNpcSpawnCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORNS"u8))
            throw new InvalidDataException("Invalid conditional NPC cast.");
        var version = reader.ReadByte();
        if (version is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid conditional NPC cast version.");
        var catalog = new RoomNpcSpawnCatalog();
        var rooms = reader.ReadByte();
        for (var index = 0; index < rooms; index++)
        {
            var room = new LayoutAddress(reader.ReadByte(), reader.ReadByte());
            var hiddenFlag = reader.ReadByte();
            var requiredFlag = version >= 8 ? reader.ReadByte() : (byte)0;
            var cast = new NpcTalkPlacement[reader.ReadByte()];
            var retainsCues = version >= 7 && reader.ReadBoolean();
            for (var i = 0; i < cast.Length; i++)
            {
                var y = reader.ReadByte();
                var x = reader.ReadByte();
                var ry = reader.ReadByte();
                var rx = reader.ReadByte();
                var text = reader.ReadUInt16();
                var cue = reader.ReadByte();
                var repeat = version >= 2 ? reader.ReadUInt16() : (ushort)0;
                var lifetime = version >= 3 ? reader.ReadUInt16() : (ushort)0;
                var moveAfter = version >= 4 ? reader.ReadUInt16() : (ushort)0;
                var moveX = version >= 4 ? reader.ReadSByte() : (sbyte)0;
                var moveY = version >= 4 ? reader.ReadSByte() : (sbyte)0;
                var required = version >= 5 ? reader.ReadByte() : (byte)0;
                var completion = version >= 5 ? reader.ReadByte() : (byte)0;
                var alternative = version >= 5 ? reader.ReadUInt16() : (ushort)0;
                NpcCueMotion? motion = null;
                if (version >= 6 && reader.ReadBoolean())
                {
                    var attached = new NpcCueMotion(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                        reader.ReadInt16(), reader.ReadInt16(), version >= 7 ? reader.ReadByte() : (byte)0);
                    if (required == 0 || attached.Duration == 0 || (attached.StepX != 0) == (attached.StepY != 0) ||
                        Math.Abs(attached.StepX) > 0x300 || Math.Abs(attached.StepY) > 0x300)
                        throw new InvalidDataException("Invalid conditional NPC movement.");
                    motion = attached;
                }
                if (required == 0 ? completion != 0 || alternative != 0
                    : text == 0 || completion == 0 || (required & completion) != 0 || alternative == 0)
                    throw new InvalidDataException("Invalid conditional NPC conversation.");
                if (Math.Abs(moveX) > 4 || Math.Abs(moveY) > 4 || y >= 128 || x >= 160 || ry > 32 || rx > 32 || (ry == 0) != (rx == 0) || (text != 0 && rx == 0) || (text == 0 && cue != 0))
                    throw new InvalidDataException("Invalid NPC spawn geometry or dialogue.");
                cast[i] = new(room.Group, room.Index, y, x, ry, rx, text, Script: cue == 0 ? null : new SceneProgram(
                    new(SceneOp.ShowText, Value: text),
                    new(SceneOp.ApplyEffect, Value: cue, Effect: SceneEffect.PublishCue),
                    new(SceneOp.End)), RepeatText: repeat, VisibleUpdates: lifetime,
                    MoveAfter: moveAfter, MoveX: moveX, MoveY: moveY,
                    CueDialogue: required == 0 ? null : new(required, completion, alternative, motion));
            }
            if (room.Group > 3 || (hiddenFlag & requiredFlag) != 0 ||
                !catalog._rooms.TryAdd(room, (hiddenFlag, requiredFlag, retainsCues, cast)))
                throw new InvalidDataException("Invalid or duplicate conditional NPC room.");
        }
        if (reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the NPC catalog.");
        return catalog;
    }
}
