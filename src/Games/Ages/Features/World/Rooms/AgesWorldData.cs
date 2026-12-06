using static Oracles.OracleGraphicsData;

namespace Oracles;

/// <summary>
/// Address-independent bridge between generated vanilla assets and the
/// Godot runtime. Rooms and tilesets are decoded on demand, then cached.
/// </summary>
public sealed class AgesWorldData
{
    internal string AssetRoot => AgesGameContent.AssetRoot;
    private const int TilesetRecordSize = 8;

    private readonly byte[] _tilesetMetadata;
    private readonly byte[] _presentRoomPacks;
    private readonly byte[] _pastRoomPacks;
    private readonly byte[] _roomsInAltWorld;
    private readonly byte[] _jabuFloodedFloors;
    private readonly Dictionary<int, byte[]> _groupTilesets = new();
    private readonly Dictionary<(int Group, int Room, int DataGroup, int LayoutGroup), OracleRoomData> _rooms = new();
    private readonly Dictionary<int, Image> _graphics = new();
    private readonly Dictionary<int, byte[]> _mappings = new();
    private readonly Dictionary<int, byte[]> _collisions = new();
    private readonly Dictionary<int, Color[,]> _palettes = new();
    private readonly Dictionary<(int Group, int Room), bool> _roomAvailability = new();
    private readonly Image _hudGraphics;
    private readonly RoomClearTile _clearTile;
    private readonly OracleAnimationData _animations;
    private OracleRoomData? _currentPaletteRoom;
    private OracleRoomData? _loadingPaletteRoom;
    private readonly (int Group, int Room, int FlagGroup, int FlagRoom, int Mask, int LayoutGroup) _makuLayout;

    internal BackgroundPaletteState BackgroundPalettes { get; }
    private readonly RoomTexturePublication _texturePublication = new();
    internal RoomTexturePublicationScope DeferTexturePublication() => _texturePublication.Defer();

    public AgesWorldData()
    {
        GeneratedTableRow maku = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "metadata/maku_tree_layout_override.tsv",
            new GeneratedTableSchema("Maku Tree layout override", GeneratedTableKeySemantics.Ordered,
                ["group", "room", "flag-group", "flag-room", "flag-mask", "layout-group"],
                headerRequired: true)).SingleRow();
        _makuLayout = (maku.Decimal(0, 0, 7), maku.HexByte(1), maku.Decimal(2, 0, 7),
            maku.HexByte(3), maku.HexByte(4), maku.HexByte(5));
        _tilesetMetadata = ReadBytes(AgesGameContent.AssetRoot + "metadata/tilesets.bin", 128 * TilesetRecordSize);
        _presentRoomPacks = ReadBytes(AgesGameContent.AssetRoot + "groups/roomPacksPresent.bin", 256);
        _pastRoomPacks = ReadBytes(AgesGameContent.AssetRoot + "groups/roomPacksPast.bin", 256);
        _roomsInAltWorld = ReadBytes(AgesGameContent.AssetRoot + "metadata/rooms_in_alt_world.bin", 256);
        _jabuFloodedFloors = ReadBytes(AgesGameContent.AssetRoot + "metadata/jabu_flooded_floors.bin", 3);
        Color[] commonBgPalette0 = LoadFourColorPalette(
            AgesGameContent.AssetRoot + "metadata/commonBgPalette0.bin");
        Color[,] textboxBgPalette1 = LoadPaletteSet(
            AgesGameContent.AssetRoot + "metadata/textboxBgPalette1.bin", 3);
        BackgroundPalettes = new BackgroundPaletteState(
            commonBgPalette0, textboxBgPalette1);
        BackgroundPalettes.Changed += RedrawLivePaletteRooms;
        _hudGraphics = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + "gfx/gfx_hud.png");
        _clearTile = new RoomClearTile(_hudGraphics, BackgroundPalettes);
        _animations = new OracleAnimationData(AgesGameContent.AssetRoot);
    }

    public bool HasRoom(int group, int room)
    {
        if (group < 0 || group > 7 || room < 0 || room > 0xff)
            return false;
        if (_roomAvailability.TryGetValue((group, room), out bool available)) return available;

        int tileset = GetTilesetId(group, room);
        if (_tilesetMetadata[tileset * TilesetRecordSize + 3] == 0)
            return false;

        int layoutGroup = _tilesetMetadata[tileset * TilesetRecordSize + 1];
        available = Godot.FileAccess.FileExists(GetRoomPath(layoutGroup, room));
        _roomAvailability.Add((group, room), available);
        return available;
    }

    public OracleRoomData LoadRoom(int group, int room)
    {
        return LoadRoom(group, room, group);
    }

    internal int? ResolveLayoutOverride(int group, int room, OracleSaveData save) =>
        group == _makuLayout.Group && room == _makuLayout.Room &&
        (save.GetRoomFlags(_makuLayout.FlagGroup, _makuLayout.FlagRoom) & _makuLayout.Mask) != 0
            ? _makuLayout.LayoutGroup : null;

    internal int? ResolveJabuTilesetOverride(int group, int room, OracleSaveData save, DungeonMapDatabase maps)
    {
        int tileset = GetTilesetId(group, room);
        int offset = tileset * TilesetRecordSize;
        // loadTilesetData.s:@checkJabuFlooded skips side-view rooms, finds the
        // actual map floor, and increments the base tileset on flooded floors.
        if (GetDungeonIndex(group, room) != 7 ||
            (_tilesetMetadata[offset + 7] & (int)TilesetFlags.Sidescroll) != 0)
            return null;
        int level = save.ReadWramByte(AgesWramAddress.wJabuWaterLevel) & 7;
        if (level >= _jabuFloodedFloors.Length)
            throw new NotSupportedException($"loadTilesetData.s:@checkJabuFlooded: room {group:x1}:{room:x2}, unsupported water level ${level:x2}.");
        if (!maps.GetDungeon(7).TryGetRoom(room, out DungeonCell cell))
            throw new InvalidOperationException($"loadTilesetData.s:@checkJabuFlooded: room {group:x1}:{room:x2} has no imported dungeon floor.");
        return (_jabuFloodedFloors[level] & (1 << cell.Floor)) != 0 ? tileset + 1 : null;
    }

    public OracleRoomData LoadRoom(int group, int room, int dataGroup, int? animalCompanion = null,
        int? layoutGroupOverride = null, int? tilesetOverride = null)
    {
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("data", group, room);
        if (!HasRoom(dataGroup, room))
            throw new InvalidOperationException($"Room {group:x1}:{room:x2} is not available.");

        int tileset = tilesetOverride ?? GetTilesetId(dataGroup, room);
        int metadataOffset = tileset * TilesetRecordSize;
        int layoutGroup = layoutGroupOverride ?? _tilesetMetadata[metadataOffset + 1];
        // ages/loadTilesetData.s:checkTilesetOverride selects tilesets
        // $0d/$0e/$0f for present room pack $7f. Import verifies that only
        // their layout groups differ, preserving this layout-only projection.
        // Ricky keeps the base layout; Dimitri uses $01; every other value
        // (including an unassigned companion) follows the Moosh branch $03.
        if (animalCompanion.HasValue && group == 0 && _presentRoomPacks[room] == 0x7f && animalCompanion != 0x0b)
            layoutGroup = animalCompanion == 0x0c ? 1 : 3;
        var key = (group, room, dataGroup, layoutGroup);
        if (_rooms.TryGetValue(key, out OracleRoomData? cached))
        {
            if (cached.TilesetId == tileset)
            {
                _loadingPaletteRoom = cached;
                cached.LoadTilesetPalette(resetLiveGraphics: true);
                diagnostics?.Mark("cached");
                return cached;
            }
            _rooms.Remove(key);
        }

        int animationGroup = _tilesetMetadata[metadataOffset + 4];
        int activeCollisions = _tilesetMetadata[metadataOffset + 6];
        byte tilesetFlags = _tilesetMetadata[metadataOffset + 7];
        // bank2.s:updateTilesetFlagsForIndoorRoomInAltWorld skips group $00,
        // and only sets (never clears) TILESETFLAG_PAST for flagged rooms.
        if (group != 0 && (_roomsInAltWorld[group * 32 + room / 8] & (1 << (room & 7))) != 0)
            tilesetFlags |= 0x80;
        string roomPath = GetRoomPath(layoutGroup, room);

        if (!_graphics.TryGetValue(tileset, out Image? graphics))
        {
            graphics = OracleGraphicsCache.LoadImage(
                AgesGameContent.AssetRoot + $"gfx/gfx_tileset{tileset:x2}.png");
            _graphics.Add(tileset, graphics);
        }
        // The importer resolves vanilla shared layout headers into per-tileset
        // files. Room-specific palette changes must not mutate this cache.
        if (!_mappings.TryGetValue(tileset, out byte[]? mappings))
        {
            mappings = ReadBytes(AgesGameContent.AssetRoot + $"layouts/tilesetMappings{tileset:x2}.bin", 2048);
            _mappings.Add(tileset, mappings);
        }
        if (!_collisions.TryGetValue(tileset, out byte[]? collisions))
        {
            collisions = ReadBytes(AgesGameContent.AssetRoot + $"layouts/tilesetCollisions{tileset:x2}.bin", 256);
            _collisions.Add(tileset, collisions);
        }
        if (!_palettes.TryGetValue(tileset, out Color[,]? palette))
        {
            palette = LoadPalette(tileset);
            _palettes.Add(tileset, palette);
        }

        // loadTilesetLayout -> setPastCliffPalettesToRed, after
        // updateTilesetFlagsForIndoorRoomInAltWorld. The room-byte $38
        // exception applies regardless of group. Only metatiles $40-$7f
        // and palette bits 6 change; flips, priority and VRAM bank survive.
        if (activeCollisions == 0 && (tilesetFlags & (int)TilesetFlags.Past) != 0 && room != 0x38)
        {
            mappings = (byte[])mappings.Clone();
            for (int tile = 0x40; tile < 0x80; tile++)
                for (int quarter = 0; quarter < 4; quarter++)
                {
                    int offset = tile * 8 + 4 + quarter;
                    if ((mappings[offset] & 7) == 6)
                        mappings[offset] &= 0xf8;
                }
        }

        byte[] layout = OracleAssetCache.ReadBytes(roomPath);
        diagnostics?.Mark("sources");
        var result = new OracleRoomData(
            group, room, tileset, animationGroup, activeCollisions, tilesetFlags,
            layout, collisions,
            graphics, _hudGraphics, mappings, palette, BackgroundPalettes,
            _animations, _texturePublication, _clearTile)
        {
            AssetRoot = AssetRoot,
            IsCompanionRegion = group == 0 && _presentRoomPacks[room] == 0x7f,
            TilesetPaletteId = _tilesetMetadata[metadataOffset + 2],
            LoadsUniqueGraphicsAfterScroll = (GetRoomTilesetByte(dataGroup, room) & 0x80) != 0
        };
        diagnostics?.Mark("logical-room");
        _rooms.Add(key, result);
        _loadingPaletteRoom = result;
        result.LoadTilesetPalette();
        diagnostics?.Mark("palette");
        return result;
    }

    internal bool IsSidescrolling(int group, int room) =>
        (_tilesetMetadata[GetTilesetId(group, room) * TilesetRecordSize + 7] & (int)TilesetFlags.Sidescroll) != 0;

    public int GetTilesetId(int group, int room)
        => GetRoomTilesetByte(group, room) & 0x7f;

    // bank1.checkRoomPack: only overworld groups participate. A change in
    // the low seven bits fades if either pack has bit 7 set.
    internal bool RequiresRoomPackFade(int group, int sourceRoom, int targetRoom)
    {
        if (group is not (0 or 1)) return false;
        byte[] packs = group == 0 ? _presentRoomPacks : _pastRoomPacks;
        int source = packs[sourceRoom], target = packs[targetRoom];
        return (source & 0x7f) != (target & 0x7f) && ((source | target) & 0x80) != 0;
    }

    private int GetRoomTilesetByte(int group, int room)
    {
        if (!_groupTilesets.TryGetValue(group, out byte[]? roomTilesets))
        {
            roomTilesets = ReadBytes(AgesGameContent.AssetRoot + $"groups/group{group}Tilesets.bin", 256);
            _groupTilesets.Add(group, roomTilesets);
        }
        return roomTilesets[room];
    }

    internal void SetCurrentPaletteRoom(OracleRoomData room)
    {
        ArgumentNullException.ThrowIfNull(room);
        _currentPaletteRoom = room;
        _loadingPaletteRoom = null;
        room.RefreshPaletteTextures();
    }

    public int GetDungeonIndex(int group, int room)
    {
        int tileset = GetTilesetId(group, room);
        int dungeon = _tilesetMetadata[tileset * TilesetRecordSize + 5];
        return dungeon == 0xff ? -1 : dungeon;
    }

    public void ValidateRepresentativeRooms()
    {
        for (int group = 0; group <= 7; group++)
        {
            for (int room = 0; room <= 0xff; room++)
            {
                if (!HasRoom(group, room))
                    continue;
                OracleRoomData loaded = LoadRoom(group, room);
                GD.Print($"Validated group {group}, room {room:x2}, tileset {loaded.TilesetId:x2}, " +
                    $"layout {loaded.WidthInTiles}x{loaded.HeightInTiles}");
                break;
            }
        }
    }

    private Color[,] LoadPalette(int tileset)
    {
        byte[] values = ReadBytes(AgesGameContent.AssetRoot + $"metadata/palette{tileset:x2}.bin", 72);
        var result = new Color[6, 4];
        for (int palette = 0; palette < 6; palette++)
        for (int shade = 0; shade < 4; shade++)
        {
            int offset = (palette * 4 + shade) * 3;
            byte r = (byte)Mathf.RoundToInt(values[offset] * 255.0f / 31.0f);
            byte g = (byte)Mathf.RoundToInt(
                values[offset + 1] * 255.0f / 31.0f);
            byte b = (byte)Mathf.RoundToInt(
                values[offset + 2] * 255.0f / 31.0f);
            result[palette, shade] = Color.Color8(r, g, b);
        }
        return result;
    }

    private static Color[] LoadFourColorPalette(string path)
    {
        byte[] values = ReadBytes(path, 12);
        var result = new Color[4];
        for (int shade = 0; shade < result.Length; shade++)
        {
            int offset = shade * 3;
            byte r = (byte)Mathf.RoundToInt(values[offset] * 255.0f / 31.0f);
            byte g = (byte)Mathf.RoundToInt(
                values[offset + 1] * 255.0f / 31.0f);
            byte b = (byte)Mathf.RoundToInt(
                values[offset + 2] * 255.0f / 31.0f);
            result[shade] = Color.Color8(r, g, b);
        }
        return result;
    }

    private static Color[,] LoadPaletteSet(string path, int paletteCount)
    {
        byte[] values = ReadBytes(
            path, paletteCount * BackgroundPaletteState.ColorsPerPalette * 3);
        var result = new Color[
            paletteCount, BackgroundPaletteState.ColorsPerPalette];
        for (int palette = 0; palette < paletteCount; palette++)
        for (int shade = 0;
             shade < BackgroundPaletteState.ColorsPerPalette;
             shade++)
        {
            int offset =
                (palette * BackgroundPaletteState.ColorsPerPalette + shade) * 3;
            result[palette, shade] = new Color(
                values[offset] / 31.0f,
                values[offset + 1] / 31.0f,
                values[offset + 2] / 31.0f);
        }
        return result;
    }

    private void RedrawLivePaletteRooms()
    {
        _currentPaletteRoom?.RefreshPaletteTextures();
        if (_loadingPaletteRoom is not null &&
            _loadingPaletteRoom != _currentPaletteRoom)
        {
            _loadingPaletteRoom.RefreshPaletteTextures();
        }
    }

    private static string GetRoomPath(int layoutGroup, int room)
    {
        string size = layoutGroup < 4 ? "small" : "large";
        return AgesGameContent.AssetRoot + $"rooms/{size}/room{layoutGroup:x2}{room:x2}.bin";
    }
}
