using Godot;
using Oracle.Core;
using System.Security.Cryptography;

namespace Oracle.Desktop;

/// <summary>Admit a catalog-built room and cache its preview artwork, independent of room identity.</summary>
internal sealed class LogicalRoomAssets(Game game, LayoutPack layouts, RoomTilesetCatalog tilesets,
    Func<string, string, Stream?> open, Season season, bool initialLayoutSwap, LayoutAddress initialRoom, RoomLoadRules? rules, CompanionRegionTilesets? companionTilesets = null, byte chosenCompanion = 0)
{
    private readonly Dictionary<(LayoutAddress Address, bool SideView, bool LayoutSwap, uint ActiveRules, bool Patched, byte Variant), LogicalRoomVisual?> _rooms = [];
    private readonly Dictionary<(LayoutAddress Room, byte Variant), RoomVramPatch?> _vramPatches = [];
    private readonly Dictionary<byte, RoomTileAnimation?> _animations = [];
    private Func<LayoutAddress, byte> _roomFlags = _ => 0;
    private Func<byte, bool> _storyFlags = _ => false;
    private Func<Season?> _scriptedSeason = () => null;

    internal void BindSeason(Func<Season?> scriptedSeason) => _scriptedSeason = scriptedSeason;

    public void BindProgress(Func<LayoutAddress, byte> roomFlags, Func<byte, bool> storyFlags)
        => (_roomFlags, _storyFlags) = (roomFlags, storyFlags);

    public LogicalRoomVisual? Admit(LayoutAddress room) => AdmitCore(room, sideView: false);
    public LogicalRoomVisual? AdmitSideView(LayoutAddress room) => AdmitCore(room, sideView: true);

    private LogicalRoomVisual? AdmitCore(LayoutAddress room, bool sideView)
    {
        var layoutSwap = game == Game.Ages && ((initialLayoutSwap && room == initialRoom) ||
            (_roomFlags(room) & 1) != 0);
        var active = rules?.ActiveMask(room, _roomFlags, _storyFlags) ?? 0;
        var currentSeason = game == Game.Seasons ? _scriptedSeason() ?? season : Season.Spring;
        var variant = game == Game.Seasons && room.Group == 0 ? (byte)currentSeason : (byte)0;
        RoomVramPatch? patch = null;
        if (!sideView && room.Group < 4)
        {
            if (!_vramPatches.TryGetValue((room, variant), out patch))
            {
                using var source = open($"room-vram-{room.Group:x2}{room.Index:x2}-{variant}", "orvp");
                patch = source is null ? null : RoomVramPatch.Read(source, game, room, variant);
                _vramPatches.Add((room, variant), patch);
            }
            if (patch is not null && !patch.IsActive(_roomFlags(room), _storyFlags))
                patch = null;
        }
        var request = (room, sideView, layoutSwap, active, patch is not null, (byte)currentSeason);
        if (_rooms.TryGetValue(request, out var cached))
            return cached;
        var selected = game == Game.Ages
            ? companionTilesets?.Select(room, chosenCompanion) ?? tilesets.AgesRoom(room.Group, room.Index, layoutSwap)
            : tilesets.SeasonsRoom(room.Group, room.Index, currentSeason);
        if (rules is not null)
            selected = rules.Select(room, selected, active, layoutSwap);
        var original = layouts.Get(selected.Layout);
        var layout = rules?.Apply(original, active) ?? original;
        var flags = selected.Tileset.Flags;
        if (((flags & 0x20) != 0) != sideView || layout.IsLarge != (room.Group >= 4))
            return Missing(request);
        var key = sideView ? TilesetAtlas.SideViewKey(selected.Tileset) : TilesetAtlas.Key(selected.Tileset);
        using var graphics = open($"atlas-{key}", "orta");
        using var properties = open($"metatiles-{MetatileProperties.Key(selected)}", "ormt");
        if (graphics is null || properties is null)
            return Missing(request);
        var atlas = TilesetAtlas.Read(graphics, game, selected.Tileset);
        var pixels = atlas.RenderRgb(layout);
        patch?.ApplyRgb(pixels, layout.Width * 16, layout.Height * 16);
        using var image = Image.CreateFromData(layout.Width * 16, layout.Height * 16, false, Image.Format.Rgb8, pixels);
        var metatiles = MetatileProperties.Read(properties, game, selected);
        var (collision, terrain) = metatiles.Compose(layout, room.Group >= 4);
        if (patch is not null)
            collision = patch.ApplyCollision(collision);
        var visual = new LogicalRoomVisual(new LogicalRoomGround(room, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex }, layout, ImageTexture.CreateFromImage(image), atlas, metatiles, selected.CollisionIndex, selected.DungeonIndex) { VramPatch = patch, TileAnimation = LoadAnimation(selected.Tileset.Animation), OverworldSeason = (Season)variant };
        _rooms.Add(request, visual);
        GD.Print($"TILESET_ATLAS_OK {game} layout={selected.Layout} key={key} {Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant()}");
        return visual;
    }

    private RoomTileAnimation? LoadAnimation(byte group)
    {
        if (group == 0xff)
            return null;
        if (_animations.TryGetValue(group, out var cached))
            return cached;
        using var pack = open($"tile-animation-{group:x2}", "ortn");
        var animation = pack is null ? null : RoomTileAnimation.Read(pack, game, group);
        _animations.Add(group, animation);
        return animation;
    }

    private LogicalRoomVisual? Missing((LayoutAddress Address, bool SideView, bool LayoutSwap, uint ActiveRules, bool Patched, byte Variant) request)
    {
        _rooms.Add(request, null);
        return null;
    }
}
