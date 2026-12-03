namespace Oracle.Core;

/// <summary>Ordinary grid adjacency; native scripts and explicit edge warps remain separate.</summary>
public sealed class OverworldEdges(Game game, IEnumerable<LayoutAddress> specialRooms)
{
    private readonly HashSet<LayoutAddress> _specialRooms = specialRooms.ToHashSet();

    public LayoutAddress? Neighbor(LayoutAddress source, ScreenEdge direction, byte x, WarpCatalog warps)
    {
        if (warps.Game != game)
            throw new ArgumentException("The warp table belongs to a different game.", nameof(warps));
        if (source.Group != 0 || _specialRooms.Contains(source) ||
            warps.FindEdge(source.Group, source.Index, direction, x) is not null)
            return null;

        var row = source.Index >> 4;
        var column = source.Index & 15;
        var limit = game == Game.Ages ? 13 : 15;
        var next = direction switch
        {
            ScreenEdge.Up when row > 0 => source.Index - 16,
            ScreenEdge.Right when column < limit => source.Index + 1,
            ScreenEdge.Down when row < limit => source.Index + 16,
            ScreenEdge.Left when column > 0 => source.Index - 1,
            _ => -1,
        };
        return next < 0 ? null : new(0, (byte)next);
    }

    /// <summary>Whether the ROM dispatches this room's exits to a special handler.</summary>
    public bool HasSpecialHandler(LayoutAddress room) => _specialRooms.Contains(room);

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORST"u8);
        writer.Write((byte)1);
        writer.Write((byte)game);
        writer.Write(checked((ushort)_specialRooms.Count));
        foreach (var room in _specialRooms.OrderBy(row => row.Group).ThenBy(row => row.Index))
        {
            writer.Write(room.Group);
            writer.Write(room.Index);
        }
    }

    public static OverworldEdges Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORST"u8) || reader.ReadByte() != 1 || reader.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid special map transition table.");
            var count = reader.ReadUInt16();
            if (count > 2048)
                throw new InvalidDataException("Invalid special map transition count.");
            var special = new HashSet<LayoutAddress>();
            for (var index = 0; index < count; index++)
            {
                var group = reader.ReadByte();
                var room = reader.ReadByte();
                if (group > 7 || room == 0 || !special.Add(new(group, room)))
                    throw new InvalidDataException("Invalid special map transition record.");
            }
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected end of special map transitions.");
            return new(game, special);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated special map transitions.", error);
        }
    }
}
