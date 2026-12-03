namespace Oracle.Core;

/// <summary>Logical room admission resolved to a physical layout and its tileset metadata.</summary>
public readonly record struct RoomTilesetSelection(LayoutAddress Layout, TilesetFields Tileset, byte CollisionIndex, byte DungeonIndex);

/// <summary>Base room assignments for every logical slot, including seasonal and submerged-layout choices.</summary>
public sealed class RoomTilesetCatalog
{
    private const int BaseRooms = 8 * 256;
    private readonly TilesetFields[] _choices;

    public RoomTilesetCatalog(Game game, IEnumerable<TilesetFields> choices)
    {
        Game = game;
        _choices = choices.ToArray();
        if (_choices.Length != RowCount(game) || _choices.Any(row => row.LayoutGroup >= LayoutPack.GroupCount(game)))
            throw new InvalidDataException("Room tileset choices contain an invalid layout group or row count.");
    }

    public Game Game { get; }

    /// <summary>Ages ordinary room selection, optionally honoring the room's layout-swap flag.</summary>
    public RoomTilesetSelection AgesRoom(byte group, byte room, bool layoutSwapped = false)
    {
        if (Game != Game.Ages)
            throw new InvalidOperationException("The selected pack is not Ages.");
        CheckGroup(group);
        var index = (group << 8) | room;
        if (layoutSwapped && group < 2)
            index += BaseRooms;
        var tileset = _choices[index];
        return new(new(tileset.LayoutGroup, room), tileset, (byte)((tileset.DungeonAndCollision >> 4) & 7),
            (tileset.Flags & 8) != 0 ? (byte)(tileset.DungeonAndCollision & 15) : (byte)0xff);
    }

    /// <summary>Selections for all four ordinary Seasons states, before story overrides.</summary>
    public RoomTilesetSelection SeasonsRoom(byte group, byte room, Season season)
    {
        if (Game != Game.Seasons)
            throw new InvalidOperationException("The selected pack is not Seasons.");
        CheckGroup(group);
        if ((byte)season > 3)
            throw new ArgumentOutOfRangeException(nameof(season));
        var index = (byte)season * BaseRooms + (group << 8) + room;
        var tileset = _choices[index];
        var dungeon = tileset.DungeonAndCollision & 15;
        return new(new(tileset.LayoutGroup, room), tileset, (byte)(tileset.DungeonAndCollision >> 4),
            dungeon == 15 ? (byte)0xff : (byte)dungeon);
    }

    private static void CheckGroup(byte group)
    {
        if (group >= 8)
            throw new ArgumentOutOfRangeException(nameof(group));
    }

    private static int RowCount(Game game) => game == Game.Ages ? BaseRooms + 2 * 256 : 4 * BaseRooms;

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORAT"u8);
        writer.Write((byte)1);
        writer.Write((byte)Game);
        foreach (var choice in _choices)
            choice.Write(writer);
    }

    public static RoomTilesetCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORAT"u8) || reader.ReadByte() != 1 || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid room tileset catalog.");
        var choices = new TilesetFields[RowCount(game)];
        for (var index = 0; index < choices.Length; index++)
            choices[index] = TilesetFields.Decode(reader.ReadBytes(8));
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data following the room tileset catalog.");
        return new(game, choices);
    }
}
