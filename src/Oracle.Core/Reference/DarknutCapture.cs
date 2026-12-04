namespace Oracle.Core;

/// <summary>One initialized Darknut from an original room object list.</summary>
public readonly record struct DarknutSpawn(byte Slot, byte Id, byte SubId, byte X, byte Y, byte Direction, byte State, byte Placement);

/// <summary>Native admission and captured body-and-sword poses with the original movement tables.</summary>
public sealed class DarknutCapture
{
    public const int Size = 32;
    public const int Anchor = 16;

    private readonly DarknutSpawn?[] _seasons;
    private readonly byte[] _poses;
    internal DarknutMotion Motion { get; }

    private DarknutCapture(byte sourceRoom, DarknutSpawn?[] seasons, byte[] poses, DarknutMotion motion)
        => (SourceRoom, _seasons, _poses, Motion) = (sourceRoom, seasons, poses, motion);

    public byte SourceRoom { get; }

    /// <summary>The captured actor is only available in its recorded room and season.</summary>
    public DarknutSpawn? VisibleIn(byte room, Season season, bool scrolling)
        => !scrolling && room == SourceRoom ? _seasons[(int)season] : null;

    public byte[] RenderRgba(int direction = 0, int frame = 0)
        => _poses.AsSpan((direction * 2 + frame) * Size * Size * 4, Size * Size * 4).ToArray();

    public DarknutPatrol CreatePatrol(DarknutSpawn spawn, RoomCollision room, ushort seed = 0x1234)
        => CreateFixturePatrol(spawn, room, seed);

    /// <summary>A wounded, stationary target for the native lethal-strike fixture.</summary>
    public DarknutPatrol CreateDefeatFixture(DarknutSpawn spawn, RoomCollision room)
        => CreateFixturePatrol(spawn with { X = 0x40 }, room, 8, startingHealth: 1);

    private DarknutPatrol CreateFixturePatrol(DarknutSpawn spawn, RoomCollision room, ushort seed, byte? startingHealth = null)
    {
        // The isolated native capture omits the prior fixed actor, but includes its initialization draw.
        var random = new OracleRandom(seed);
        random.Next();
        return new(Motion, room, new((ushort)(spawn.X << 8), (ushort)(spawn.Y << 8)), random,
            spawn.SubId, spawn.Placement, startingHealth);
    }

    /// <summary>Read the native rendered poses for an additional subtype, independent of placement.</summary>
    public static byte[][] ReadVariantPoses(Stream source, byte subtype)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORDV\x01"u8) || reader.ReadByte() != subtype)
            throw new InvalidDataException("Invalid Darknut variant artwork.");
        const int frameBytes = Size * Size * 4;
        var frames = Enumerable.Range(0, 8).Select(_ => reader.ReadBytes(frameBytes)).ToArray();
        if (frames.Any(frame => frame.Length != frameBytes) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Darknut variant frame data.");
        return frames;
    }

    public static DarknutCapture Read(Stream source, byte? expectedRoom = null)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORDE"u8) || reader.ReadByte() != 5 ||
                reader.ReadByte() != (byte)Game.Seasons)
                throw new InvalidDataException("Invalid Darknut capture header.");
            var sourceRoom = reader.ReadByte();
            if (expectedRoom is byte room && sourceRoom != room)
                throw new InvalidDataException("Invalid Darknut capture source room.");

            var seasons = new DarknutSpawn?[4];
            for (var season = 0; season < seasons.Length; season++)
            {
                var count = reader.ReadByte();
                if (count == 0)
                    continue;
                if (count != 1)
                    throw new InvalidDataException("Expected zero or one Darknut per season.");

                var spawn = new DarknutSpawn(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                    reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                if (spawn.Slot >= 16 || spawn.Placement >= 8 || spawn.Id != 0x48 || spawn.SubId != 1 ||
                    spawn.X >= RoomBackground.Width || spawn.Y >= RoomBackground.Height || spawn.Direction >= 4)
                    throw new InvalidDataException("The capture contains an unsupported enemy placement.");
                seasons[season] = spawn;
            }

            const int spriteBytes = 8 * Size * Size * 4;
            var tables = reader.ReadBytes(DarknutMotion.ByteCount);
            var poses = reader.ReadBytes(spriteBytes);
            if (tables.Length != DarknutMotion.ByteCount || poses.Length != spriteBytes || source.ReadByte() != -1)
                throw new InvalidDataException("Invalid Darknut capture length.");
            return new DarknutCapture(sourceRoom, seasons, poses, new DarknutMotion(tables));
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Darknut spawn capture.", error);
        }
    }
}
