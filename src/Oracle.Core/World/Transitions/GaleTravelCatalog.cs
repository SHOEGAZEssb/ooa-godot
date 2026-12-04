namespace Oracle.Core;

public readonly record struct GaleDestination(LayoutAddress Room, byte LandingTile, byte Popup);

/// <summary>Seed tree destinations in the original menu order, separate from room objects.</summary>
public sealed class GaleTravelCatalog
{
    private readonly Game _game;
    private readonly GaleDestination[][] _groups;

    private GaleTravelCatalog(Game game, GaleDestination[][] groups)
        => (_game, _groups) = (game, groups);

    public static GaleTravelCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORGT\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid Gale Seed destination pack.");

        var groups = new GaleDestination[game == Game.Ages ? 2 : 1][];
        for (byte group = 0; group < groups.Length; group++)
        {
            var destinations = new List<GaleDestination>();
            var terminated = false;
            var usedRooms = new HashSet<byte>();
            for (var index = 0; index < 8; index++)
            {
                var room = reader.ReadByte();
                var tile = reader.ReadByte();
                var popup = reader.ReadByte();
                if (room == 0)
                {
                    if (tile != 0 || popup != 0)
                        throw new InvalidDataException("Invalid Gale Seed destination terminator.");
                    terminated = true;
                    continue;
                }
                if (terminated || !usedRooms.Add(room) || (tile & 15) >= 10 || (tile >> 4) >= 8 ||
                    popup is < 0x15 or > 0x19)
                    throw new InvalidDataException("Invalid Gale Seed destination row.");
                destinations.Add(new(new(group, room), tile, popup));
            }
            if (destinations.Count == 0)
                throw new InvalidDataException("Missing Gale Seed destinations.");
            groups[group] = destinations.ToArray();
        }
        if (reader.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Gale Seed destination pack.");
        return new(game, groups);
    }

    public GaleTravelMenu? Open(byte group, Func<LayoutAddress, byte> roomFlags)
    {
        if (group >= _groups.Length)
            return null;
        var rows = _groups[group].AsEnumerable();
        // the first present Ages entry is omitted until the original scent seedling is planted
        if (_game == Game.Ages && group == 0 && (roomFlags(_groups[0][0].Room) & 0x80) == 0)
            rows = rows.Skip(1);
        var visited = rows.Where(row => (roomFlags(row.Room) & DungeonMapRules.VisitedFlag) != 0).ToArray();
        return visited.Length == 0 ? null : new(visited);
    }
}

public sealed class GaleTravelMenu
{
    private int _index;
    public IReadOnlyList<GaleDestination> Destinations { get; }
    public GaleDestination Selected => Destinations[_index];

    internal GaleTravelMenu(GaleDestination[] destinations)
        => Destinations = Array.AsReadOnly(destinations);

    public bool Move(DPad direction)
    {
        var step = direction switch
        {
            DPad.Right or DPad.Down => 1,
            DPad.Left or DPad.Up => -1,
            _ => 0,
        };
        if (step == 0 || Destinations.Count == 1)
            return false;
        _index = (_index + step + Destinations.Count) % Destinations.Count;
        return true;
    }
}
