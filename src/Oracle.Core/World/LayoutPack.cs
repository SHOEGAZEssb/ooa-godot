using System.Text;

namespace Oracle.Core;

/// <summary>Versioned, ordered physical room layouts for exactly one source game.</summary>
public sealed class LayoutPack
{
    private static readonly byte[] Magic = "ORLY"u8.ToArray();
    private const byte Version = 1;
    private readonly RoomLayout[] _layouts;

    public LayoutPack(Game game, IEnumerable<RoomLayout> layouts)
    {
        Game = game;
        _layouts = layouts.ToArray();
        if (_layouts.Length != GroupCount(game) * 256)
            throw new InvalidDataException($"{game} pack must have {GroupCount(game) * 256} layouts.");
        for (var i = 0; i < _layouts.Length; i++)
            if (_layouts[i].IsLarge != IsLargeGroup(game, i >> 8))
                throw new InvalidDataException($"{game} layout ${i:x4} has the wrong storage size.");
    }

    public Game Game { get; }
    public int Count => _layouts.Length;

    public RoomLayout Get(LayoutAddress address) => address.Group < GroupCount(Game)
        ? _layouts[address.Group * 256 + address.Index]
        : throw new ArgumentOutOfRangeException(nameof(address), address, $"{Game} has no such physical group.");

    public static int GroupCount(Game game) => game switch
    {
        Game.Ages => 6,
        Game.Seasons => 7,
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    public static bool IsLargeGroup(Game game, int group)
    {
        if ((uint)group >= GroupCount(game))
            throw new ArgumentOutOfRangeException(nameof(group));

        return group >= GroupCount(game) - 2;
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write((byte)Game);
        foreach (var layout in _layouts)
            layout.WriteStorage(writer);
    }

    public static LayoutPack Read(Stream source, Game expectedGame)
    {
        using var reader = new BinaryReader(source, Encoding.UTF8, leaveOpen: true);
        var header = reader.ReadBytes(Magic.Length + 2);
        if (header.Length != Magic.Length + 2 || !header.AsSpan(0, Magic.Length).SequenceEqual(Magic) ||
            header[Magic.Length] != Version)
            throw new InvalidDataException($"{expectedGame}: invalid layout magic or version.");
        if (header[Magic.Length + 1] != (byte)expectedGame)
            throw new InvalidDataException($"{expectedGame}: wrong game in layout pack.");

        var layouts = new RoomLayout[GroupCount(expectedGame) * 256];
        for (var i = 0; i < layouts.Length; i++)
        {
            var large = IsLargeGroup(expectedGame, i >> 8);
            var expectedLength = large ? 176 : 80;
            var bytes = reader.ReadBytes(expectedLength);
            if (bytes.Length != expectedLength)
                throw new InvalidDataException($"{expectedGame}: truncated layout ${i:x4}.");
            layouts[i] = new RoomLayout(large, bytes);
        }

        if (source.ReadByte() != -1)
            throw new InvalidDataException($"{expectedGame}: unexpected trailing bytes in layout pack.");

        return new LayoutPack(expectedGame, layouts);
    }
}
