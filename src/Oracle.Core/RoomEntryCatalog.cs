using System.Text;

namespace Oracle.Core;

/// <summary>Source-backed entrance selection for the supported rooms, before tile substitutions.</summary>
public sealed class RoomEntryCatalog
{
    private static readonly byte[] Magic = "ORAD"u8.ToArray();
    private const byte Version = 7;
    private readonly byte[] _offsets;
    private readonly TilesetFields[] _choices;
    private readonly byte[] _makuFloors;

    public RoomEntryCatalog(Game game, ReadOnlySpan<byte> offsets, IEnumerable<TilesetFields> choices,
        ReadOnlySpan<byte> makuFloors = default)
    {
        Game = game;
        var (offsetCount, choiceCount) = Shape(game);
        _offsets = offsets.ToArray();
        _choices = choices.ToArray();
        _makuFloors = makuFloors.ToArray();
        if (_offsets.Length != offsetCount || _choices.Length != choiceCount ||
            _makuFloors.Length != FloorBytes(game) || _choices.Any(x => x.LayoutGroup >= LayoutPack.GroupCount(game)))
            throw new InvalidDataException($"{game}: invalid entrance catalog dimensions or layout group.");
    }

    public Game Game { get; }

    /// <summary>Resolve the present Maku Tree entrance at logical address $0038.</summary>
    public RoomEntry MakuTree(bool rescued, bool swapLayoutGroup = false)
    {
        RequireGame(Game.Ages);
        var choice = (swapLayoutGroup ? 2 : 0) + (rescued ? 1 : 0);
        return new RoomEntry(new LayoutAddress(_choices[choice].LayoutGroup, 0x38), _choices[choice], (byte)choice);
    }

    /// <summary>Resolve the rescued route, including the opened barrier in each room capture.</summary>
    public RoomEntry MakuPassage(byte room) => room switch
    {
        MakuWalk.TreeRoom => MakuTree(rescued: true) with { Variant = 4 },
        MakuWalk.TownRoom when Game == Game.Ages => new(new LayoutAddress(_choices[4].LayoutGroup, room), _choices[4], 5),
        MakuWalk.TownRoom => throw new InvalidOperationException("The Maku passage is only available in Ages."),
        _ => throw new ArgumentOutOfRangeException(nameof(room)),
    };

    /// <summary>Resolve a room in the admitted Maku Road column, starting with the city entrance.</summary>
    public RoomEntry MakuPath(byte room = MakuWalk.PathRoom)
    {
        RequireGame(Game.Ages);
        if (!MakuWalk.IsPathRoom(room))
            throw new ArgumentOutOfRangeException(nameof(room));

        var tileset = _choices[5];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, room), tileset,
            (byte)(6 + MakuWalk.PathRoom - room));
    }

    /// <summary>Resolve the two sides of the actual Lynna Village doorway.</summary>
    public RoomEntry PastMakuGate(bool inside)
    {
        RequireGame(Game.Ages);
        var tileset = _choices[inside ? 9 : 8];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup,
            inside ? MakuWalk.PastPathRoom : MakuWalk.TownRoom), tileset, inside ? (byte)13 : (byte)12);
    }

    /// <summary>Resolve a supported room immediately beyond the past entrance.</summary>
    public RoomEntry PastMakuInterior(byte room = MakuShutterRoom.Room) => room switch
    {
        MakuShutterRoom.Room => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 14 },
        0x0a => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 15 },
        _ => throw new ArgumentOutOfRangeException(nameof(room)),
    };

    /// <summary>Resolve the present or past Maku Road floor graph.</summary>
    public DungeonFloor MakuRoadFloor(bool past = false)
    {
        RequireGame(Game.Ages);
        return new DungeonFloor(_makuFloors.AsSpan(past ? DungeonFloor.CellCount : 0, DungeonFloor.CellCount));
    }

    /// <summary>Resolve the source room of the Maku Road 30-Rupee reward.</summary>
    public RoomEntry MakuRupeeRoom()
    {
        RequireGame(Game.Ages);
        var tileset = _choices[6];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 5), tileset, 10);
    }

    /// <summary>Resolve the original pushblock stairs chamber in past Maku Road.</summary>
    public RoomEntry MakuPushRoom()
    {
        RequireGame(Game.Ages);
        var tileset = _choices[7];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 9), tileset, 11);
    }

    /// <summary>Resolve the first Temple Remains screen at logical address $0014.</summary>
    public RoomEntry TempleRemains(Season season, bool lava)
    {
        RequireGame(Game.Seasons);
        if ((uint)season >= 4)
            throw new ArgumentOutOfRangeException(nameof(season));

        var choice = (int)season + (lava ? 4 : 0);
        var index = lava ? unchecked((byte)(0x14 + _offsets[(int)season])) : (byte)0x14;
        return new RoomEntry(new LayoutAddress(_choices[choice].LayoutGroup, index), _choices[choice], (byte)choice);
    }

    /// <summary>Resolve the verified spring destination east of default Temple Remains.</summary>
    public RoomEntry TempleRemainsEast()
    {
        var entry = TempleRemains(Season.Spring, lava: false);
        return new RoomEntry(new LayoutAddress(entry.Layout.Group, 0x15), entry.Tileset, 8);
    }

    /// <summary>Resolve the verified spring destination below default Temple Remains.</summary>
    public RoomEntry TempleRemainsSouth()
    {
        var entry = TempleRemains(Season.Spring, lava: false);
        return new RoomEntry(new LayoutAddress(entry.Layout.Group, 0x24), entry.Tileset, 9);
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write((byte)Game);
        writer.Write(_offsets);
        foreach (var choice in _choices)
            choice.Write(writer);
        writer.Write(_makuFloors);
    }

    public static RoomEntryCatalog Read(Stream source, Game expectedGame)
    {
        using var reader = new BinaryReader(source, Encoding.UTF8, leaveOpen: true);
        var header = reader.ReadBytes(6);
        if (header.Length != 6 || !header.AsSpan(0, 4).SequenceEqual(Magic) ||
            header[4] != Version || header[5] != (byte)expectedGame)
            throw new InvalidDataException($"{expectedGame}: invalid entrance pack header.");

        var (offsetCount, choiceCount) = Shape(expectedGame);
        var offsets = reader.ReadBytes(offsetCount);
        var choices = new TilesetFields[choiceCount];
        for (var index = 0; index < choices.Length; index++)
            choices[index] = TilesetFields.Decode(reader.ReadBytes(8));
        var floors = reader.ReadBytes(FloorBytes(expectedGame));
        if (source.ReadByte() != -1)
            throw new InvalidDataException($"{expectedGame}: trailing bytes in entrance catalog.");

        return new RoomEntryCatalog(expectedGame, offsets, choices, floors);
    }

    private void RequireGame(Game expected)
    {
        if (Game != expected)
            throw new InvalidOperationException($"Cannot resolve a room in {expected} from a {Game} catalog.");
    }

    private static int FloorBytes(Game game) => game == Game.Ages ? 2 * DungeonFloor.CellCount : 0;

    private static (int Offsets, int Choices) Shape(Game game) => game switch
    {
        Game.Ages => (0, 10),
        Game.Seasons => (4, 8),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };
}
