namespace Oracle.Core;

/// <summary>One initialized actor from the original spring route's southern room object list.</summary>
public readonly record struct DarknutSpawn(byte Slot, byte Id, byte SubId, byte X, byte Y, byte Direction, byte State);

/// <summary>Native admission and a single captured body-and-sword pose, not enemy AI.</summary>
public sealed class TempleEnemyPreview
{
    public const int Size = 32;
    public const int Anchor = 16;

    private readonly DarknutSpawn?[] _seasons;
    private readonly byte[] _pose;

    private TempleEnemyPreview(DarknutSpawn?[] seasons, byte[] pose)
        => (_seasons, _pose) = (seasons, pose);

    /// <summary>The supported object belongs to the settled southern room only.</summary>
    public DarknutSpawn? VisibleIn(byte room, Season season, bool scrolling)
        => !scrolling && room == TempleWalk.SouthRoom ? _seasons[(int)season] : null;

    public byte[] RenderRgba() => (byte[])_pose.Clone();

    public static TempleEnemyPreview Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORDE"u8) || reader.ReadByte() != 1 ||
                reader.ReadByte() != (byte)Game.Seasons || reader.ReadByte() != TempleWalk.SouthRoom)
                throw new InvalidDataException("Not a southern Temple Remains enemy capture.");

            var seasons = new DarknutSpawn?[4];
            for (var season = 0; season < seasons.Length; season++)
            {
                var count = reader.ReadByte();
                if (count == 0)
                    continue;
                if (count != 1)
                    throw new InvalidDataException("Expected zero or one Darknut per season.");

                var spawn = new DarknutSpawn(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                    reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                if (spawn.Slot >= 16 || spawn.Id != 0x48 || spawn.SubId != 1 ||
                    spawn.X >= RoomBackground.Width || spawn.Y >= RoomBackground.Height || spawn.Direction >= 4)
                    throw new InvalidDataException("The capture contains an unsupported enemy placement.");
                seasons[season] = spawn;
            }

            var pose = reader.ReadBytes(Size * Size * 4);
            if (pose.Length != Size * Size * 4 || source.ReadByte() != -1)
                throw new InvalidDataException("Invalid Darknut sprite capture length.");
            return new TempleEnemyPreview(seasons, pose);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Darknut spawn capture.", error);
        }
    }
}
