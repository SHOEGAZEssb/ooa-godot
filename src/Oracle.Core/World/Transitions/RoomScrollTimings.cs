namespace Oracle.Core;

/// <summary>Original room preparation, camera settle, and input release timings.</summary>
public readonly record struct RoomScrollTiming(byte Setup, byte Settle, byte Release);

/// <summary>Imported timings for the measured opening scrolls. Rooms without records use the ordinary schedule.</summary>
public sealed class RoomScrollTimings
{
    private readonly Dictionary<(byte Source, byte Destination, ScreenEdge Direction), RoomScrollTiming> _timings;

    private RoomScrollTimings(Dictionary<(byte, byte, ScreenEdge), RoomScrollTiming> timings) => _timings = timings;

    internal RoomScrollTiming? Find(LayoutAddress from, LayoutAddress to, ScreenEdge direction) =>
        from.Group == 0 && to.Group == 0 && _timings.TryGetValue((from.Index, to.Index, direction), out var timing)
            ? timing : null;

    /// <summary>Read the native opening room timing table for the selected game.</summary>
    public static RoomScrollTimings Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORHT\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("The opening scroll timing pack does not match the game.");
        var length = reader.ReadByte();
        var rows = new Dictionary<(byte, byte, ScreenEdge), RoomScrollTiming>();
        for (var index = 0; index < length; index++)
        {
            var from = reader.ReadByte();
            var to = reader.ReadByte();
            var edge = reader.ReadByte();
            var (setup, settle, release) = (reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            if (edge > 3 || setup is 0 or > 32 || settle is 0 or > 16 || release > 32 ||
                !rows.TryAdd((from, to, (ScreenEdge)edge), new(setup, settle, release)))
                throw new InvalidDataException("Invalid or duplicate opening scroll timing.");
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes in the opening scroll timings.");
        return new(rows);
    }
}
