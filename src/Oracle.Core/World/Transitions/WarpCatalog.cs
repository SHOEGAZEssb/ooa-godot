namespace Oracle.Core;

/// <summary>A destination as selected by the native source table, before destination-table resolution.</summary>
public readonly record struct WarpRequest(byte Group, byte Index, byte Transition);

/// <summary>Logical arrival room, short position, and native destination transition.</summary>
public readonly record struct WarpDestination(byte Room, byte Tile, byte Transition)
{
    public int Kind => Transition & 15;
    public int Parameter => Transition >> 4;
}

/// <summary>One ordered source-table entry, optionally jumping to a tile-specific list.</summary>
public readonly record struct WarpSource(byte Flags, byte Selector, byte Operand, byte Mode)
{
    public bool IsDefault => (Flags & 0x80) != 0;
    public bool IsPointer => (Flags & 0xc0) == 0x40;
    public int Quadrants => Flags & 15;
    public ushort Pointer => (ushort)(Operand | Mode << 8);
    public WarpRequest Request => new((byte)(Mode >> 4), Operand, (byte)(Mode & 15));
}

public readonly record struct WarpSelection(WarpRequest Request, byte Selector, bool TileSpecific, bool UsedDefault);

/// <summary>Native explicit warp selection, independent of Link's tile or the transition executor.</summary>
public sealed class WarpCatalog
{
    private readonly ushort[] _sources;
    private readonly Dictionary<ushort, WarpSource> _rows;
    private readonly WarpDestination[][] _destinations;

    public WarpCatalog(Game game, IEnumerable<ushort> sources, IReadOnlyDictionary<ushort, WarpSource> rows,
        IEnumerable<WarpDestination[]> destinations)
    {
        Game = game;
        _sources = sources.ToArray();
        _rows = rows.ToDictionary();
        _destinations = destinations.Select(group => group.ToArray()).ToArray();
        if (_sources.Length != 8 || _destinations.Length != 8 || _sources.Any(source => !_rows.ContainsKey(source)) ||
            _destinations.Any(group => group.Length is 0 or > 256))
            throw new InvalidDataException("Invalid logical warp tables.");
        foreach (var (address, row) in _rows)
            if (address is < 0x4000 or > 0x7ffc ||
                (row.IsPointer && !_rows.ContainsKey(row.Pointer)) ||
                (!row.IsDefault && !_rows.ContainsKey((ushort)(address + 4))) ||
                (!row.IsPointer && !(Game == Game.Ages && row.Flags == 0xff) && Resolve(row.Request) is null))
                throw new InvalidDataException($"Invalid warp source at ${address:x4}.");
    }

    public Game Game { get; }
    public int SourceCount => _rows.Count;
    public int DestinationCount => _destinations.Sum(group => group.Length);

    /// <summary>Resolve the source selected after Link is already eligible to enter a warp tile.</summary>
    public WarpSelection? FindTile(byte group, byte room, byte tile)
    {
        var address = Start(group);
        var selector = room;
        var tileSpecific = false;
        for (var budget = _rows.Count; budget > 0; budget--)
        {
            var row = _rows[address];
            if (Game == Game.Ages && row.Flags == 0xff)
                return null; // the caller owns disabled-warps, no-match and implicit dungeon stairs
            if (row.IsDefault)
                return new(row.Request, row.Selector, tileSpecific, UsedDefault: row.Selector != selector || row.Quadrants != 0);
            if (row.IsPointer && row.Selector == selector)
            {
                selector = tile;
                tileSpecific = true;
                address = row.Pointer;
                continue;
            }
            if (!row.IsPointer && row.Quadrants == 0 && row.Selector == selector)
                return new(row.Request, row.Selector, tileSpecific, UsedDefault: false);
            address += 4;
        }
        throw new InvalidDataException("Recursive warp source list.");
    }

    /// <summary>Select a vertical edge warp using the native game/group split for Link's x coordinate.</summary>
    public WarpRequest? FindEdge(byte group, byte room, ScreenEdge edge, byte x)
    {
        if (edge is not (ScreenEdge.Up or ScreenEdge.Down))
            return null;
        var address = Start(group);
        var split = group >= 4 ? 0x80 : Game == Game.Ages ? 0x58 : 0x60;
        var quadrant = (1 << ((int)edge + (x >= split ? 1 : 0)));
        for (var budget = _rows.Count; budget > 0; budget--)
        {
            var row = _rows[address];
            if (row.IsDefault)
                return null;
            if (row.Selector == room)
            {
                if (row.IsPointer)
                {
                    address = row.Pointer;
                    continue;
                }
                if ((row.Quadrants & quadrant) != 0)
                    return row.Request with { Transition = (byte)(row.Request.Transition | (edge == ScreenEdge.Down ? 0x40 : 0)) };
            }
            address += 4;
        }
        throw new InvalidDataException("Recursive warp source list.");
    }

    /// <summary>Resolve a table destination; Seasons applies the native group-two offset first.</summary>
    public WarpDestination? Resolve(WarpRequest request, byte seasonsGroup2Offset = 0)
    {
        if (request.Group >= _destinations.Length)
            return null;
        var index = Game == Game.Seasons && request.Group == 2 ? (byte)(request.Index + seasonsGroup2Offset) : request.Index;
        var group = _destinations[request.Group];
        return index < group.Length ? group[index] : null;
    }

    private ushort Start(byte group) => group < 8 ? _sources[group] : throw new ArgumentOutOfRangeException(nameof(group));

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORWP"u8);
        writer.Write((byte)1);
        writer.Write((byte)Game);
        foreach (var start in _sources)
            writer.Write(start);
        writer.Write(checked((ushort)_rows.Count));
        foreach (var (address, row) in _rows.OrderBy(entry => entry.Key))
        {
            writer.Write(address);
            writer.Write(row.Flags);
            writer.Write(row.Selector);
            writer.Write(row.Operand);
            writer.Write(row.Mode);
        }
        foreach (var group in _destinations)
        {
            writer.Write(checked((ushort)group.Length));
            foreach (var arrival in group)
            {
                writer.Write(arrival.Room);
                writer.Write(arrival.Tile);
                writer.Write(arrival.Transition);
            }
        }
    }

    public static WarpCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORWP"u8) || reader.ReadByte() != 1 || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid warp catalog header.");
            var sources = new ushort[8];
            for (var group = 0; group < sources.Length; group++)
                sources[group] = reader.ReadUInt16();
            var count = reader.ReadUInt16();
            if (count is 0 or > 4096)
                throw new InvalidDataException("Invalid warp source count.");
            var rows = new Dictionary<ushort, WarpSource>(count);
            for (var i = 0; i < count; i++)
                if (!rows.TryAdd(reader.ReadUInt16(), new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte())))
                    throw new InvalidDataException("Duplicate warp source.");
            var destinations = new WarpDestination[8][];
            for (var group = 0; group < destinations.Length; group++)
            {
                var length = reader.ReadUInt16();
                if (length is 0 or > 256)
                    throw new InvalidDataException("Invalid warp destination count.");
                var entries = new WarpDestination[length];
                for (var index = 0; index < length; index++)
                    entries[index] = new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                destinations[group] = entries;
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the warp catalog.");
            return new(game, sources, rows, destinations);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated warp catalog.", error);
        }
    }
}
