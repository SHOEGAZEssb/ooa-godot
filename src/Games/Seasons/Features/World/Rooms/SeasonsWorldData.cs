
namespace Oracles;

// native Seasons room/tileset data; story composition shares these live palettes.
internal sealed class SeasonsWorldData
{
    internal const string Root = SeasonsGameContent.AssetRoot;
    internal OracleAnimationData Animations { get; } = new(Root);
    private readonly ScreenTransitionGraphicsDatabase _transitionGraphics = new(Root);
    internal BackgroundPaletteState Palettes { get; }
    internal Color[,] SpritePalettes { get; set; } = new Color[8,4];
    private readonly Dictionary<(int Group,int Room,int Season),GeneratedTableRow> _rooms = [];
    private readonly Dictionary<(int Group,int Room,int Season,string Layout),OracleRoomData> _roomCache = [];
    private readonly Dictionary<int,string> _destroyedKeep = Table("destroyed_keep", ["room","layout","source"])
        .Rows.ToDictionary(row => row.HexByte(0), row => row.RequiredString(1));
    private readonly RoomTexturePublication _texturePublication = new();
    internal RoomTexturePublicationScope DeferTexturePublication() => _texturePublication.Defer();
    private readonly Dictionary<string,List<SeasonsGraphicsUpload>> _graphics = new(StringComparer.Ordinal);
    private OracleRoomData? _currentRoom;
    private Image? _caravanGraphics, _moblinGraphics;
    private readonly Dictionary<(int Group, int Room), GeneratedTableRow> _moblinHouse =
        Table("moblin_house", ["group","room","position","width","pairs","sprite","inverted","source"])
            .Rows.ToDictionary(row => (row.Decimal(0, 0, 7), row.HexByte(1)));
    private readonly AlternateWorldFlags _alternateWorld = new(Root);
    private readonly byte[] _roomPacks = OracleAssetCache.ReadBytes(Root + "world/room_packs.bin");
    private readonly byte[] _packSeasons = OracleAssetCache.ReadBytes(Root + "world/pack_seasons.bin");
    private readonly ILookup<int, GeneratedTableRow> _sceneryByRoom =
        Table("scenery",["room","kind","position","tile","attribute","source"]).Rows.ToLookup(row => row.HexByte(0));
    private readonly ILookup<(int Group, int Room), RoomFlagTile> _roomFlagTiles =
        Table("room_flag_tiles", ["group", "room", "flag-group", "flag-room", "mask", "position", "tile", "match", "season", "source"])
            .Rows.ToLookup(
                row => (row.Decimal(0, 0, 7), row.HexByte(1)),
                row => new RoomFlagTile(
                    FlagGroup: row.Decimal(2, 0, 7),
                    FlagRoom: row.HexByte(3),
                    FlagMask: (byte)row.HexByte(4),
                    TileOrigin: MetatileOrigin(row.HexByte(5)),
                    TileId: (byte)row.HexByte(6),
                    Match: (byte)row.HexByte(7),
                    Season: row.RequiredString(8) == "*" ? null : row.Decimal(8, 0, 3)));

    private readonly record struct RoomFlagTile(int FlagGroup, int FlagRoom, byte FlagMask,
        Vector2 TileOrigin, byte TileId, byte Match, int? Season);

    internal SeasonsWorldData()
    {
        var textColors = OracleGraphicsData.LoadPalette(Root + "metadata/textboxBgPalette1.bin",3);
        var textbox = new Color[3,4];
        for (int palette = 0; palette < 3; palette++)
        for (int shade = 0; shade < 4; shade++) textbox[palette,shade] = textColors[palette,shade];
        Palettes = new(OracleGraphicsData.LoadPaletteColors(Root + "metadata/commonBgPalette0.bin"),textbox);
        Palettes.Changed += () => _currentRoom?.RefreshPaletteTextures();
        foreach (var row in Table("rooms",["room","season","tileset","layout-group","unique-header","graphics-header","palette-header","animation","active-collisions","flags","layout","mapping","post-scroll-gfx","group","dungeon","source","support"]).Rows)
            _rooms.Add((row.Decimal(13,0,7),row.HexByte(0),row.Decimal(1,0,3)),row);
        foreach (var row in Table("graphics",["header","order","asset","address","source-offset","tile-count"]).Rows)
        {
            string header = row.RequiredString(0);
            if (!_graphics.TryGetValue(header,out var uploads)) _graphics.Add(header,uploads = []);
            if (row.UnsignedDecimal(1) != uploads.Count) throw row.Invalid(1,"source-ordered graphics uploads");
            uploads.Add(new(Root + row.RequiredString(2),row.HexWord(3),row.HexWord(4),row.HexByte(5)));
        }
        foreach (var row in _rooms.Values)
        {
            string unique = row.RequiredString(4);
            if (_graphics.ContainsKey(unique)) continue;
            var native = _transitionGraphics.ForTileset(row.HexByte(2), row.Decimal(1, 0, 3));
            // palette-only unique headers need no bitmap upload; LoadRoom publishes their tileset palette.
            if (_transitionGraphics.Uploads(native.Unique).All(upload => upload.Palette >= 0))
                _graphics.Add(unique, []);
        }
    }
    private static GeneratedTable Table(string name,string[] columns) => GeneratedTable.Load(
        Root + $"world/{name}.tsv",new($"Seasons world {name}",GeneratedTableKeySemantics.Ordered,columns,headerRequired:true));
    internal bool HasRoom(int group,int room,int season = 0) => _rooms.TryGetValue((group,room,season),out var row) && row.RequiredString(16) == "navigation";
    internal string? UnavailableRoomReason(int group, int room) => !_rooms.TryGetValue((group, room, 0), out var row)
        ? $"data/seasons/tilesetAssignments.s: room ${group:x1}:{room:x2} is not imported."
        : row.RequiredString(16) == "navigation" ? null : row.RequiredString(15) + ": " + row.RequiredString(16);
    internal int GetDungeonIndex(int group,int room)
    {
        if (!_rooms.TryGetValue((group,room,0),out var row))
            throw new NotSupportedException($"data/seasons/tilesetAssignments.s: room ${group:x1}:{room:x2} is not imported.");
        int index = row.HexByte(14);
        return index == 0xff ? -1 : index;
    }
    internal IReadOnlyList<SeasonsGraphicsUpload> Graphics(string header) => header == "UNIQUE_GFXH_NONE" ? [] :
        _graphics.TryGetValue(header,out var uploads) ? uploads :
        throw new NotSupportedException($"data/seasons/gfxHeaders.s: unbound graphics header {header}.");

    internal OracleRoomData LoadRoom(int room, int season, int group = 0, OracleSaveData? save = null)
    {
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("data", group, room);
        string? replacement = null;
        if (group == 0 && save?.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed) == true &&
            _destroyedKeep.TryGetValue(room, out replacement))
            season = DefaultSeason(0xff, save.ReadField("wAnimalCompanion"));
        if (!_rooms.TryGetValue((group, room, season), out var row))
            throw new NotSupportedException($"data/seasons/roomStateModifiers.s: room ${group:x1}:{room:x2}, season ${season:x2} is not imported.");
        if (row.RequiredString(16) != "navigation") throw new NotSupportedException($"{row.RequiredString(15)}: {row.RequiredString(16)}.");
        string layout = replacement ?? row.RequiredString(10);
        var key = (group, room, season, layout);
        if (!_roomCache.TryGetValue(key, out var result))
        {
            Image graphics = BuildRoomGraphics(row.RequiredString(5), row.RequiredString(4));
            result = new OracleRoomData(group, room, row.HexByte(2), row.HexByte(7), row.HexByte(8),
                _alternateWorld.Apply(group, room, (byte)row.HexByte(9)),
                OracleGraphicsData.ReadBytes(Root + $"world/rooms/{layout}.bin", group < 4 ? 80 : 176),
                OracleGraphicsData.ReadBytes(Root + $"world/rooms/collisions-{row.RequiredString(11)}.bin", 256),
                graphics, OracleGraphicsCache.LoadImage(Root + "gfx/gfx_hud.png"),
                OracleGraphicsData.ReadBytes(Root + $"world/rooms/mappings-{row.RequiredString(11)}.bin", 2048),
                RoomPalette(row.RequiredString(10), season), Palettes, Animations, _texturePublication)
            {
                AssetRoot = Root,
                IsCompanionRegion = group == 0 && RoomPack(room) == 0xff,
                TilesetStateModifier = season,
                TilesetPaletteId = _transitionGraphics.PaletteForTileset(row.HexByte(2), season),
                LoadsUniqueGraphicsAfterScroll = row.Decimal(12, 0, 1) != 0,
                BackgroundBank0Graphics = BackgroundBank0(group, room)
            };
            _roomCache.Add(key, result);
        }
        diagnostics?.Mark("decoded");
        ActivateRoom(result);
        result.LoadTilesetPalette(resetLiveGraphics: true);
        return result;
    }

    internal int RoomPack(int room) => _roomPacks[room];
    internal void ApplyUniqueGraphics(OracleRoomData room, int header)
    {
        Image graphics = room.CaptureLiveGraphics();
        foreach (var upload in _transitionGraphics.Uploads(header))
        {
            if (upload.Palette >= 0)
                throw new NotSupportedException($"Seasons unique graphics ${header:x2}: palette upload requires its native palette handler.");
            ScreenTransitionRenderer.ApplyUpload(graphics, upload);
        }
        room.SetLiveGraphics(graphics, false);
        room.UniqueGraphicsOverride = header;
    }
    internal void ApplyWarpSeason(int pack, OracleSaveData save, OracleRuntimeState memory)
    {
        bool spring = save.HasGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring);
        if (spring || pack != 0)
            memory.SetField("wRoomStateModifier", (byte)DefaultSeason(
                spring && pack < 0xf0 ? pack & 15 : pack, save.ReadField("wAnimalCompanion")));
    }

    internal int DefaultSeason(int pack, int companion) => pack < 0xf0 ? _packSeasons[pack] :
        pack == 0xff ? (companion - (SpecialObjectId.Ricky - 1)) & 3 : 1;

    private Image? BackgroundBank0(int group, int room)
    {
        // slot 4 starts at $8800. TREE_GFXH_02 starts at $9200.
        const int moblinStartTile = 0, caravanStartTile = 0xa0;
        if (_moblinHouse.TryGetValue((group, room), out var row))
            return _moblinGraphics ??= LoadObjectTiles(row.RequiredString(5), moblinStartTile, row.Decimal(6, 0, 1) != 0);
        if (group == 0 && room is 0x97 or 0x98)
            return _caravanGraphics ??= LoadObjectTiles("spr_caravan", caravanStartTile, false);
        return null;
    }

    private static Image LoadObjectTiles(string sprite, int firstTile, bool inverted)
    {
        const int side = 8, columns = 16, size = columns * side;
        var graphics = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        graphics.Fill(Colors.White);
        Image source = OracleGraphicsCache.LoadImage(Root + $"gfx/{sprite}.png");
        // background shade zero is opaque even when the source sheet is also used for OAM.
        Color[,] shades = { { Colors.White, new Color("aaaaaa"), new Color("555555"), Colors.Black } };
        for (int tile = 0; tile < source.GetWidth() * source.GetHeight() / (side * side); tile++)
            OracleTileRenderer.DrawTileToImage(graphics, source, tile, 0, shades,
                (firstTile + tile) % columns * side, (firstTile + tile) / columns * side,
                interleaved: true, spriteEncoding: inverted);
        return graphics;
    }

    internal const int NatzuBridgeRoom = 0x56;

    internal void ApplyScenery(OracleRoomData room, OracleSaveData save, long tick)
    {
        // tileReplacement_group0Map56 leaves the river layout intact, even with flag $40.
        if (room.Group == 0 && room.Id == NatzuBridgeRoom &&
            save.ReadField("wAnimalCompanion") == SpecialObjectId.Dimitri) return;
        // a different room can own the flag for a water level or a linked entrance.
        foreach (var tile in _roomFlagTiles[(room.Group, room.Id)])
        {
            if (tile.Season is int season && season != room.TilesetStateModifier) continue;
            if ((save.GetRoomFlags(tile.FlagGroup, tile.FlagRoom) & tile.FlagMask) != tile.Match) continue;
            room.SetPositionTileAndCollision(tile.TileOrigin, tile.TileId, collision: null, animationTick: tick);
        }
        if (_moblinHouse.TryGetValue((room.Group, room.Id), out var house) &&
            save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed))
        {
            const int stride = 32, tileSize = 8;
            int position = house.HexWord(2);
            room.SetBackgroundMappingRectangle(new(position % stride * tileSize, position / stride * tileSize),
                house.UnsignedDecimal(3), Convert.FromHexString(house.RequiredString(4)), tick);
        }
        if (room.Group != 0) return;
        // tileReplacement_group0Map4b removes the three roof tiles above the Keep.
        const int roofRoom = 0x4b, firstRoofTile = 0x73, lastRoofTile = 0x75, bareCliff = 0x40;
        if (room.Id == roofRoom && save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed))
            for (int tile = firstRoofTile; tile <= lastRoofTile; tile++)
                room.SetPositionTileAndCollision(MetatileOrigin(tile), bareCliff, null, tick);
        // loadTilesetData.s selects $20 only while the Gnarled entrance is closed.
        if (room.Id == 0x96)
            ApplyUniqueGraphics(room, save.HasRoomFlag(0,0x96,0x80) ? 0x04 : 0x20);
        bool troupe = room.Id == 0x98 && !save.HasRoomFlag(0, 0x98, 0x40);
        bool wagon = room.Id == 0x97 && !save.HasGlobalFlag(0x0a);
        if (troupe)
        {
            room.SetPackedLayoutWithoutGraphics(0x14, 0);
            room.SetPackedLayoutWithoutGraphics(0x24, 0);
        }
        foreach (var row in _sceneryByRoom[room.Id])
        {
            int position = row.HexWord(2);
            byte tile = (byte)row.HexByte(3), attribute = (byte)row.HexByte(4);
            string kind = row.RequiredString(1);
            if (kind == "season-tile" && room.TilesetStateModifier != attribute) continue;
            if (kind == "gate-tile" && !save.HasRoomFlag(0, room.Id, 0x80)) continue;
            if (kind is "mapping" or "collision" && !troupe && !wagon) continue;
            if (kind is "gate-tile" or "season-tile")
                room.SetPositionTileAndCollision(MetatileOrigin(position), tile, collision: null, animationTick: tick);
            else if (kind == "collision") room.SetPackedTileCollision((byte)position, tile);
            else if (kind == "mapping")
                room.SetBackgroundMappingRectangle(new((position & 31) * 8, (position >> 5) * 8), 1,
                    new byte[] { tile, attribute, (byte)(tile + 1), attribute }, tick);
            else throw row.Invalid(1, "a scenery mapping, collision or tile write");
        }
    }

    private static Vector2 MetatileOrigin(int packedPosition)
    {
        int column = packedPosition & 0x0f;
        int row = packedPosition >> 4;
        return new Vector2(column, row) * OracleRoomData.MetatileSize;
    }

    internal void ActivateRoom(OracleRoomData room)
    {
        var entry = _roomCache.Single(pair => ReferenceEquals(pair.Value, room));
        var row = _rooms[(entry.Key.Group, entry.Key.Room, entry.Key.Season)];
        _currentRoom = room;
        SpritePalettes = OracleGraphicsData.LoadPalette(Root + $"world/rooms/{row.RequiredString(10)}-{entry.Key.Season}-spr.bin");
    }
    private static Color[,] RoomPalette(string layout, int season)
    {
        Color[,] source = OracleGraphicsData.LoadPalette(Root + $"world/rooms/{layout}-{season}-bg.bin");
        var colors = new Color[6, 4];
        for (int palette = 0; palette < 6; palette++)
        for (int shade = 0; shade < 4; shade++) colors[palette, shade] = source[palette + 2, shade];
        return colors;
    }

    internal Image NativeRoomGraphics(int room, int season, int group = 0)
    {
        var row = _rooms[(group, room, season)];
        if (row.RequiredString(16) != "navigation") throw new NotSupportedException($"{row.RequiredString(15)}: {row.RequiredString(16)}.");
        return BuildRoomGraphics(row.RequiredString(5), row.RequiredString(4));
    }
    private Image BuildRoomGraphics(params string[] headers)
    {
        Image output = Image.CreateEmpty(128, 128, false, Image.Format.Rgba8);
        output.Fill(Colors.White);
        foreach (string header in headers)
        foreach (var upload in Graphics(header))
        {
            if ((upload.Address & 1) != 1 || upload.Address < 0x8800 || upload.Address >= 0x9800)
                throw new NotSupportedException($"Seasons room {header}: unexpected VRAM upload ${upload.Address:x4}.");
            Image source = OracleGraphicsCache.LoadImage(upload.Asset);
            int count = upload.Count == 0 ? source.GetWidth() / 8 * (source.GetHeight() / 8) : upload.Count;
            int first = ((upload.Address & 0xfff0) - 0x8800) / 16;
            for (int tile = 0; tile < count; tile++)
            {
                Vector2I origin = OracleTileRenderer.SourceTileOrigin(source, upload.SourceOffset / 16 + tile, false);
                output.BlitRect(source, new Rect2I(origin, new Vector2I(8, 8)), new Vector2I((first + tile) % 16 * 8, (first + tile) / 16 * 8));
            }
        }
        return output;
    }
}

internal readonly record struct SeasonsGraphicsUpload(string Asset,int Address,int SourceOffset,int Count);
