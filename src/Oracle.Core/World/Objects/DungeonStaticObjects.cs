namespace Oracle.Core;

/// <summary>Initial slot for an object whose position follows a dungeon session.</summary>
public readonly record struct DungeonStaticObject(byte Kind, byte Room, byte EncodedId, byte Subtype, byte Y, byte X)
{
    public byte Id => (byte)(EncodedId & 127);
    public bool SecondaryEnableBit => (EncodedId & 128) != 0;
    internal WalkingPosition Position => new((ushort)(X << 8), (ushort)(Y << 8));
}

/// <summary>Native static object slots by dungeon, separate from a room's ordinary spawn list.</summary>
public sealed class DungeonStaticObjects
{
    private readonly DungeonStaticObject[][] _dungeons;
    private DungeonStaticObjects(DungeonStaticObject[][] dungeons) => _dungeons = dungeons;

    public ReadOnlySpan<DungeonStaticObject> ForDungeon(byte dungeon)
        => dungeon < _dungeons.Length ? _dungeons[dungeon] : [];

    public static DungeonStaticObjects Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSD\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid dungeon static object catalog header.");
        var dungeons = new DungeonStaticObject[game == Game.Ages ? 16 : 12][];
        for (var dungeon = 0; dungeon < dungeons.Length; dungeon++)
        {
            var count = reader.ReadByte();
            if (count > 32)
                throw new InvalidDataException("Too many native dungeon static objects.");
            var objects = new DungeonStaticObject[count];
            for (var slot = 0; slot < count; slot++)
            {
                var kind = reader.ReadByte();
                if (kind is < 3 or > 5)
                    throw new InvalidDataException("Unknown native dungeon static object kind.");
                objects[slot] = new(kind, reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                    reader.ReadByte(), reader.ReadByte());
            }
            dungeons[dungeon] = objects;
        }
        if (source.ReadByte() >= 0)
            throw new InvalidDataException("Unexpected bytes after the dungeon static object catalog.");
        return new(dungeons);
    }
}
