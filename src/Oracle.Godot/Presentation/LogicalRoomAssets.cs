using Godot;
using Oracle.Core;
using System.Security.Cryptography;

namespace Oracle.Desktop;

/// <summary>Admit a catalog-built room and cache its preview artwork, independent of room identity.</summary>
internal sealed class LogicalRoomAssets(Game game, LayoutPack layouts, RoomTilesetCatalog tilesets,
    Func<string, string, Stream?> open, Season season, bool initialLayoutSwap, LayoutAddress initialRoom)
{
    private readonly Dictionary<(LayoutAddress Address, bool SideView, bool LayoutSwap), LogicalRoomVisual?> _rooms = [];
    private Func<LayoutAddress, byte>? _roomFlags;

    public void BindRoomFlags(Func<LayoutAddress, byte> roomFlags) => _roomFlags = roomFlags;

    public LogicalRoomVisual? Admit(LayoutAddress room) => AdmitCore(room, sideView: false);
    public LogicalRoomVisual? AdmitSideView(LayoutAddress room) => AdmitCore(room, sideView: true);

    private LogicalRoomVisual? AdmitCore(LayoutAddress room, bool sideView)
    {
        var layoutSwap = game == Game.Ages && ((initialLayoutSwap && room == initialRoom) ||
            ((_roomFlags?.Invoke(room) ?? 0) & 1) != 0);
        var request = (room, sideView, layoutSwap);
        if (_rooms.TryGetValue(request, out var cached))
            return cached;
        var selected = game == Game.Ages
            ? tilesets.AgesRoom(room.Group, room.Index, layoutSwap)
            : tilesets.SeasonsRoom(room.Group, room.Index, season);
        var layout = layouts.Get(selected.Layout);
        var flags = selected.Tileset.Flags;
        if (((flags & 0x20) != 0) != sideView || game == Game.Ages && (flags & 0x40) != 0 || layout.IsLarge != (room.Group >= 4))
            return Missing(request);
        var key = sideView ? TilesetAtlas.SideViewKey(selected.Tileset) : TilesetAtlas.Key(selected.Tileset);
        using var graphics = open($"atlas-{key}", "orta");
        using var properties = open($"metatiles-{MetatileProperties.Key(selected)}", "ormt");
        if (graphics is null || properties is null)
            return Missing(request);
        var atlas = TilesetAtlas.Read(graphics, game, selected.Tileset);
        var pixels = atlas.RenderRgb(layout);
        using var image = Image.CreateFromData(layout.Width * 16, layout.Height * 16, false, Image.Format.Rgb8, pixels);
        var metatiles = MetatileProperties.Read(properties, game, selected);
        var (collision, terrain) = metatiles.Compose(layout, room.Group >= 4);
        var visual = new LogicalRoomVisual(new LogicalRoomGround(room, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex }, layout, ImageTexture.CreateFromImage(image), atlas, metatiles, selected.CollisionIndex, selected.DungeonIndex);
        _rooms.Add(request, visual);
        GD.Print($"TILESET_ATLAS_OK {game} layout={selected.Layout} key={key} {Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant()}");
        return visual;
    }

    private LogicalRoomVisual? Missing((LayoutAddress Address, bool SideView, bool LayoutSwap) request)
    {
        _rooms.Add(request, null);
        return null;
    }
}
