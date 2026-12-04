namespace Oracle.Core;

/// <summary>One native dungeon's logical group and indexed 8×8 floors.</summary>
public sealed record DungeonLayout(byte Group, IReadOnlyList<DungeonFloor> Floors);

/// <summary>All dungeon floor grids from the original ROM directory.</summary>
public sealed class DungeonLayoutCatalog
{
    private readonly DungeonLayout[] _layouts;

    public DungeonLayoutCatalog(Game game, IEnumerable<DungeonLayout> layouts)
    {
        Game = game;
        _layouts = layouts.Select(dungeon => new DungeonLayout(dungeon.Group, dungeon.Floors.ToArray())).ToArray();
        if (_layouts.Length != (game == Game.Ages ? 16 : 12) ||
            _layouts.Any(dungeon => dungeon.Group is not (4 or 5) || dungeon.Floors.Count is 0 or > 8))
            throw new InvalidDataException("Invalid native dungeon layout catalog.");
    }

    public Game Game { get; }

    public DungeonLayout? Get(byte dungeon) => dungeon < _layouts.Length ? _layouts[dungeon] : null;

    /// <summary>Read a floor by dungeon and native zero-based floor index.</summary>
    public DungeonFloor? Floor(byte dungeon, byte floor)
        => dungeon < _layouts.Length && floor < _layouts[dungeon].Floors.Count ? _layouts[dungeon].Floors[floor] : null;

    /// <summary>Resolve an ordinary same-floor neighbor only for a uniquely placed source room.</summary>
    public LayoutAddress? Neighbor(LayoutAddress room, byte dungeonIndex, ScreenEdge direction)
    {
        if (dungeonIndex >= _layouts.Length || room.Index == 0)
            return null;
        var dungeon = _layouts[dungeonIndex];
        if (dungeon.Group != room.Group)
            return null;
        DungeonFloor? floor = null;
        foreach (var candidate in dungeon.Floors)
        {
            var count = candidate.Occurrences(room.Index);
            if (count == 0)
                continue;
            if (count != 1 || floor is not null)
                return null; // No carried floor cell yet for aliased room indices.
            floor = candidate;
        }
        return floor?.Neighbor(room.Index, direction) is { } next ? new(room.Group, next) : null;
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORDL"u8);
        writer.Write((byte)1);
        writer.Write((byte)Game);
        foreach (var dungeon in _layouts)
        {
            writer.Write(dungeon.Group);
            writer.Write((byte)dungeon.Floors.Count);
            foreach (var floor in dungeon.Floors)
                writer.Write(floor.Rooms);
        }
    }

    public static DungeonLayoutCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORDL"u8) || reader.ReadByte() != 1 || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid native dungeon layout header.");
            var dungeons = new DungeonLayout[game == Game.Ages ? 16 : 12];
            for (var index = 0; index < dungeons.Length; index++)
            {
                var group = reader.ReadByte();
                var count = reader.ReadByte();
                if (group is not (4 or 5) || count is 0 or > 8)
                    throw new InvalidDataException("Invalid native dungeon floor count or group.");
                var floors = new DungeonFloor[count];
                for (var floor = 0; floor < count; floor++)
                    floors[floor] = new DungeonFloor(reader.ReadBytes(DungeonFloor.CellCount));
                dungeons[index] = new(group, floors);
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in native dungeon layout catalog.");
            return new(game, dungeons);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated native dungeon layout catalog.", error);
        }
    }
}
