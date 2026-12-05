namespace Oracle.Core;

/// <summary>Original room preparation, camera settle, input release, and optional early music restoration.</summary>
public readonly record struct RoomScrollTiming(byte Setup, byte Settle, byte Release, byte? MusicRestore = null);

/// <summary>Imported timings for the measured opening scrolls. Rooms without records use the ordinary schedule.</summary>
public sealed class RoomScrollTimings
{
    private readonly record struct Edge(byte Source, byte Destination, ScreenEdge Direction);
    private readonly record struct Schedule(RoomScrollTiming First, RoomScrollTiming? Repeat);
    private readonly Dictionary<Edge, Schedule> _timings;

    private RoomScrollTimings(Dictionary<Edge, Schedule> timings) => _timings = timings;

    internal RoomScrollTiming? Find(LayoutAddress from, LayoutAddress to, ScreenEdge direction, bool repeated = false)
    {
        if (from.Group != 0 || to.Group != 0 || !_timings.TryGetValue(new(from.Index, to.Index, direction), out var schedule))
            return null;
        return repeated ? schedule.Repeat ?? schedule.First : schedule.First;
    }

    /// <summary>Read the native opening room timing table for the selected game.</summary>
    public static RoomScrollTimings Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORHT"u8))
            throw new InvalidDataException("Invalid opening scroll timing pack.");
        var version = reader.ReadByte();
        if (version is not (1 or 2 or 3) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("The opening scroll timing pack does not match the game.");
        var length = reader.ReadByte();
        var rows = new Dictionary<Edge, Schedule>();
        for (var index = 0; index < length; index++)
        {
            var from = reader.ReadByte();
            var to = reader.ReadByte();
            var edge = reader.ReadByte();
            var visit = version >= 3 ? reader.ReadByte() : (byte)0;
            var (setup, settle, release) = (reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            var musicRestore = version >= 2 ? reader.ReadByte() : byte.MaxValue;
            if (edge > 3 || visit > 1 || setup is 0 or > 32 || settle is 0 or > 16 || release > 32 ||
                (musicRestore != byte.MaxValue && musicRestore >= setup + settle + (edge % 2 == 0 ? 32 : 40)))
                throw new InvalidDataException("Invalid opening scroll timing.");
            var key = new Edge(from, to, (ScreenEdge)edge);
            var timing = new RoomScrollTiming(setup, settle, release, musicRestore == byte.MaxValue ? null : musicRestore);
            if (visit == 0)
            {
                if (!rows.TryAdd(key, new(timing, null)))
                    throw new InvalidDataException("Duplicate first opening scroll timing.");
            }
            else
            {
                if (!rows.TryGetValue(key, out var schedule) || schedule.Repeat is not null)
                    throw new InvalidDataException("An opening return scroll must follow its first timing.");
                rows[key] = schedule with { Repeat = timing };
            }
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes in the opening scroll timings.");
        return new(rows);
    }
}
