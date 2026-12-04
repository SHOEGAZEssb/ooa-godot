namespace Oracle.Core;

/// <summary>Room-local actor placements, gated by the same room flag as their native spawner.</summary>
public sealed class RoomNpcSpawnCatalog
{
    private readonly Dictionary<LayoutAddress, (byte HiddenFlag, NpcTalkPlacement[] Cast)> _rooms = [];

    public IEnumerable<NpcTalkPlacement> In(LayoutAddress room, byte roomFlags)
        => _rooms.TryGetValue(room, out var cast) && (roomFlags & cast.HiddenFlag) == 0 ? cast.Cast : [];

    public static RoomNpcSpawnCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORNS"u8))
            throw new InvalidDataException("Invalid conditional NPC cast.");
        var version = reader.ReadByte();
        if (version is not (1 or 2 or 3 or 4) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid conditional NPC cast version.");
        var catalog = new RoomNpcSpawnCatalog();
        var rooms = reader.ReadByte();
        for (var index = 0; index < rooms; index++)
        {
            var room = new LayoutAddress(reader.ReadByte(), reader.ReadByte());
            var hiddenFlag = reader.ReadByte();
            var cast = new NpcTalkPlacement[reader.ReadByte()];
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
                if (Math.Abs(moveX) > 4 || Math.Abs(moveY) > 4 || y >= 128 || x >= 160 || ry is 0 or > 32 || rx is 0 or > 32 || (text == 0 && cue != 0))
                    throw new InvalidDataException("Invalid NPC spawn geometry or dialogue.");
                cast[i] = new(room.Group, room.Index, y, x, ry, rx, text, Script: cue == 0 ? null : new SceneProgram(
                    new(SceneOp.ShowText, Value: text),
                    new(SceneOp.ApplyEffect, Value: cue, Effect: SceneEffect.PublishCue),
                    new(SceneOp.End)), RepeatText: repeat, VisibleUpdates: lifetime,
                    MoveAfter: moveAfter, MoveX: moveX, MoveY: moveY);
            }
            if (room.Group > 3 || !catalog._rooms.TryAdd(room, (hiddenFlag, cast)))
                throw new InvalidDataException("Invalid or duplicate conditional NPC room.");
        }
        if (reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the NPC catalog.");
        return catalog;
    }
}
