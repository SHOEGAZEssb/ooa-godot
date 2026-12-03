using Godot;
using Oracle.Core;
using System.Security.Cryptography;

namespace Oracle.Desktop;

/// <summary>Admit a catalog-built room and cache its preview artwork, independent of room identity.</summary>
internal sealed class LogicalRoomAssets(Game game, LayoutPack layouts, RoomTilesetCatalog tilesets,
    Func<string, string, Stream?> open, Season season, bool initialLayoutSwap, LayoutAddress initialRoom)
{
    private readonly Dictionary<LayoutAddress, LogicalRoomVisual?> _rooms = [];

    public LogicalRoomVisual? Admit(LayoutAddress room)
    {
        if (_rooms.TryGetValue(room, out var cached))
            return cached;
        var selected = game == Game.Ages
            ? tilesets.AgesRoom(room.Group, room.Index, initialLayoutSwap && room == initialRoom)
            : tilesets.SeasonsRoom(room.Group, room.Index, season);
        var layout = layouts.Get(selected.Layout);
        var flags = selected.Tileset.Flags;
        if ((flags & 0x20) != 0 || game == Game.Ages && (flags & 0x40) != 0 || layout.IsLarge != (room.Group >= 4))
            return Missing(room);
        var key = TilesetAtlas.Key(selected.Tileset);
        using var graphics = open($"atlas-{key}", "orta");
        using var properties = open($"metatiles-{MetatileProperties.Key(selected)}", "ormt");
        if (graphics is null || properties is null)
            return Missing(room);
        var atlas = TilesetAtlas.Read(graphics, game, selected.Tileset);
        var pixels = atlas.RenderRgb(layout);
        using var image = Image.CreateFromData(layout.Width * 16, layout.Height * 16, false, Image.Format.Rgb8, pixels);
        var metatiles = MetatileProperties.Read(properties, game, selected);
        var (collision, terrain) = metatiles.Compose(layout, room.Group >= 4);
        var visual = new LogicalRoomVisual(new LogicalRoomGround(room, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex }, layout, ImageTexture.CreateFromImage(image), atlas, metatiles, selected.CollisionIndex, selected.DungeonIndex);
        _rooms.Add(room, visual);
        GD.Print($"TILESET_ATLAS_OK {game} layout={selected.Layout} key={key} {Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant()}");
        return visual;
    }

    private LogicalRoomVisual? Missing(LayoutAddress room)
    {
        _rooms.Add(room, null);
        return null;
    }
}
