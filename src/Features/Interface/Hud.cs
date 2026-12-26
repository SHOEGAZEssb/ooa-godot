using static Oracles.OracleGraphicsData;

namespace Oracles;

/// <summary>Builds the two-row status bar from gfx_hud, map_hud_normal and updateStatusBar_body positions.</summary>
public partial class Hud : Node2D
{
    private const int MapStride = 32;
    private const int VisibleColumns = 20;

    private ImageTexture? _composedTexture;
    private Image _hudTiles = null!;
    private byte[] _hudShades = null!;
    private int _hudTileWidth;
    private byte[] _hudPalettePixels = null!;
    private readonly byte[] _backgroundPixels = new byte[160 * 16 * 4];
    private Image _itemIcons1 = null!;
    private Image _itemIcons2 = null!;
    private Image _itemIcons3 = null!;
    private Color[,] _itemPalettes = null!;
    private TreasureDatabase? _treasures;
    private InventoryState? _inventory;
    private bool _statusBarHidden;
    private Color _hiddenStatusBarFade = new(0, 0, 0, 0);

    public int Rupees { get; set; }
    public int HealthQuarters { get; set; } = 12;
    public int MaxHealthQuarters { get; set; } = 12;
    public int EquippedB { get; set; }
    public int EquippedA { get; set; }
    public int DungeonIndex { get; set; } = -1;
    public byte TilesetFlags { get; set; }

    [Export] public string AssetRoot { get; set; } = string.Empty;
    private bool _resourcesPrepared;
    private StatusBarCurrencyDatabase? _currency;
    internal StatusBarCurrencyDatabase Currency => _currency ??= new(AssetRoot);
    private byte _loadedCurrencyGraphicsFlags;
    public override void _Ready() => PrepareResources();

    internal void PrepareResources()
    {
        if (_resourcesPrepared) return;
        _resourcesPrepared = true;
        HudPalette = LoadPaletteColors(AssetRoot + "metadata/commonBgPalette0.bin");
        _hudTiles = LoadPng(AssetRoot + "gfx/gfx_hud.png");
        _hudShades = OracleTileRenderer.CapturePaletteShades(_hudTiles, false);
        _hudTileWidth = _hudTiles.GetWidth();
        using (Image colors = Image.CreateEmpty(4, 1, false, Image.Format.Rgba8))
        {
            for (int shade = 0; shade < 4; shade++) colors.SetPalettePixel(shade, 0, HudPalette[shade]);
            _hudPalettePixels = colors.GetData();
        }
        _itemIcons1 = LoadPng(AssetRoot + "gfx/spr_item_icons_1.png");
        _itemIcons2 = LoadPng(AssetRoot + "gfx/spr_item_icons_2.png");
        _itemIcons3 = LoadPng(AssetRoot + "gfx/spr_item_icons_3.png");
        _itemPalettes = ItemIconAtlas.LoadStandardSpritePalettes(AssetRoot);
        Refresh();
    }

    public void Initialize(TreasureDatabase treasures, InventoryState inventory)
    {
        _treasures = treasures;
        _inventory = inventory;
        Refresh();
    }

    public override void _Draw()
    {
        DrawTexture(GetComposedTexture(includeVisibility: true), Vector2.Zero);
        if (_statusBarHidden && _hiddenStatusBarFade.A > 0.0f)
        {
            var bounds = new Rect2(
                Vector2.Zero,
                new Vector2(
                    OracleRoomData.ViewportWidth,
                    OracleRoomData.GameplayScreenTop));
            DrawRect(bounds, _hiddenStatusBarFade);
        }
    }

    internal Image ComposeBackgroundImage() =>
        Image.CreateFromData(160, 16, false, Image.Format.Rgba8, _backgroundPixels);

    internal Image ComposeImage()
    {
        Image result = ComposeBackgroundImage();
        DrawEquippedItems(result);
        return result;
    }

    internal Image ComposeDisplayImage()
    {
        if (!_statusBarHidden) return ComposeImage();
        // hideStatusBar_body replaces the complete strip with tile $00's
        // palette-0 shade 2. Supported callers clear HUD OAM or retain the
        // background priority that hides equipped-item sprites.
        Image result = Image.CreateEmpty(160, 16, false, Image.Format.Rgba8);
        result.Fill(HudPalette[2].TruncateRgba8());
        return result;
    }

    internal Texture2D GetComposedTexture(bool includeVisibility = false)
    {
        using Image frame = includeVisibility ? ComposeDisplayImage() : ComposeImage();
        if (_composedTexture is null) _composedTexture = ImageTexture.CreateFromImage(frame);
        else _composedTexture.Update(frame);
        return _composedTexture;
    }

    private void DrawEquippedItems(Image? output = null)
    {
        if (_treasures is null || _inventory is null)
            return;
        if (EquippedB == TreasureId.BiggoronSword)
        {
            StatusBarLayout.DrawBiggoronSword(AssetRoot, this, output: output);
            return;
        }
        // wInventoryB is the left button slot in original RAM; wInventoryA is
        // the right slot. Item sprites are drawn over the tilemap status bar.
        DisplayRecord equippedB =
            _treasures.GetButtonDisplay(EquippedB, _inventory);
        DisplayRecord equippedA =
            _treasures.GetButtonDisplay(EquippedA, _inventory);
        DrawItemIcon(
            equippedB,
            new Vector2(EquippedB == TreasureId.Harp ? 16 : 8, 0), output);
        DrawItemIcon(
            equippedA,
            new Vector2((EquippedA == TreasureId.Harp ? 56 : 48) +
                8 * StatusBarLayout.ExtraHeartOffset(MaxHealthQuarters), 0), output);
        // drawTreasureExtraTiles writes attribute $80. Nonzero BG pixels
        // therefore have priority over the overlapping equipped-item OAM.
        DrawItemExtra(equippedB, new Vector2(16, 8), output);
        DrawItemExtra(equippedA, new Vector2(56 +
            8 * StatusBarLayout.ExtraHeartOffset(MaxHealthQuarters), 8), output);
    }

    public void Refresh()
    {
        BuildBackgroundPixels();
        QueueRedraw();
    }

    internal void LoadCommonGraphics(byte tilesetFlags)
    {
        _loadedCurrencyGraphicsFlags = tilesetFlags;
        Refresh();
    }

    /// <summary>
    /// With wDontUpdateStatusBar=$77, cleared tiles and attributes expose tile $00's palette-0 color 2.
    /// </summary>
    public void HideStatusBar()
    {
        _inventory?.RuntimeState.SetField("wDontUpdateStatusBar",0xff);
        _statusBarHidden = true;
        _hiddenStatusBarFade = new Color(0, 0, 0, 0);
        Visible = true;
        QueueRedraw();
    }

    /// <summary>Applies the owning palette thread to the cleared status-bar strip.</summary>
    public void SetHiddenStatusBarFade(Color color, float alpha)
    {
        _hiddenStatusBarFade = new Color(
            color.R,
            color.G,
            color.B,
            Mathf.Clamp(alpha, 0.0f, 1.0f));
        if (_statusBarHidden)
            QueueRedraw();
    }

    public void ShowStatusBar()
    {
        _inventory?.RuntimeState.SetField("wDontUpdateStatusBar",0);
        RestoreStatusBarPresentation();
    }

    internal void RestoreStatusBarPresentation()
    {
        _statusBarHidden = false;
        _hiddenStatusBarFade = new Color(0, 0, 0, 0);
        Visible = true;
        QueueRedraw();
    }

    private void BuildBackgroundPixels()
    {
        byte[] map = BuildStatusMap();
        byte[] flags = StatusBarLayout.ReadMap(AssetRoot, MaxHealthQuarters, EquippedB, true);
        if (flags.Length != 64)
            throw new InvalidOperationException("Normal HUD maps must contain 64 bytes.");

        for (int row = 0; row < 2; row++)
        for (int column = 0; column < VisibleColumns; column++)
        {
            int mapOffset = row * MapStride + column;
            DrawHudTile(
                map[mapOffset],
                flags[mapOffset],
                column * 8,
                row * 8);
        }
    }

    private byte[] BuildStatusMap()
    {
        byte[] map = StatusBarLayout.ReadMap(AssetRoot, MaxHealthQuarters, EquippedB);
        if (map.Length != 64)
            throw new InvalidOperationException("Normal HUD map must contain 64 bytes.");

        int offset = StatusBarLayout.ExtraHeartOffset(MaxHealthQuarters);
        map[0x0a + offset] = 0x09;
        // updateStatusBar_body writes the displayed rupee digits at $2a-$2c
        // independently of the dungeon-only key field at $0a-$0c.
        WriteRupeeDigits(map);
        if (DungeonKeyDisplayActive)
        {
            map[0x0a + offset] = (byte)Currency.KeyTile;
            map[0x0b + offset] = 0x1b;
            map[0x0c + offset] = (byte)(0x10 + Mathf.Clamp(
                _inventory?.GetDungeonSmallKeys(DungeonIndex) ?? 0, 0, 9));
        }
        WriteHearts(map);
        return map;
    }

    private void WriteRupeeDigits(byte[] map)
    {
        int value = Mathf.Clamp(Rupees, 0, 999);
        int offset = StatusBarLayout.ExtraHeartOffset(MaxHealthQuarters);
        map[0x2a + offset] = (byte)(0x10 + value / 100);
        map[0x2b + offset] = (byte)(0x10 + value / 10 % 10);
        map[0x2c + offset] = (byte)(0x10 + value % 10);
    }

    private void WriteHearts(byte[] map)
    {
        StatusBarLayout.WriteHearts(map, MaxHealthQuarters, HealthQuarters);
    }

    private void DrawHudTile(
        byte tile,
        byte flags,
        int destinationX,
        int destinationY)
    {
        int tileX = tile % 16 * 8;
        int tileY = tile / 16 * 8;
        bool flipX = (flags & 0x20) != 0;
        bool flipY = (flags & 0x40) != 0;

        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
        {
            int readX = tileX + (flipX ? 7 - x : x);
            int readY = tileY + (flipY ? 7 - y : y);
            int shade = _hudShades[readY * _hudTileWidth + readX];
            if (Currency.TryGetReplacementShade(_loadedCurrencyGraphicsFlags, tile, flags,
                flipX ? 7 - x : x, flipY ? 7 - y : y, out int replacement)) shade = replacement;
            _hudPalettePixels.AsSpan(shade * 4, 4).CopyTo(_backgroundPixels.AsSpan(
                ((destinationY + y) * 160 + destinationX + x) * 4, 4));
        }
    }

    private void DrawItemIcon(DisplayRecord display, Vector2 position, Image? output)
    {
        if (!display.HasIcon)
            return;

        DrawItemSprite(display.LeftSprite,
            ItemIconAtlas.EquippedLeftPalette(OracleAssetPack.GameFor(AssetRoot), display.LeftSprite, display.LeftPalette),
            position, output);
        if (display.RightSprite != 0)
            DrawItemSprite(display.RightSprite, display.RightPalette, position + new Vector2(8, 0), output);
    }

    private void DrawItemExtra(DisplayRecord display, Vector2 position, Image? output)
    {
        if (_inventory is null) return;
        Span<TreasureExtraTile> tiles = stackalloc TreasureExtraTile[4];
        int count = TreasureExtraTiles.Write(OracleAssetPack.GameFor(AssetRoot), display, _inventory, true, tiles);
        foreach (TreasureExtraTile tile in tiles[..count])
            DrawHudOverlayTile(tile.Tile, position + new Vector2(tile.X, tile.Y), output,
                priorityOnly: (tile.Attributes & 0x80) != 0);
    }

    private void DrawHudOverlayTile(
        int tile,
        Vector2 position,
        Image? output,
        bool priorityOnly = false)
    {
        int sourceX = tile % 16 * 8;
        int sourceY = tile / 16 * 8;
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
        {
            Color sourceColor = _hudTiles.GetPixel(sourceX + x, sourceY + y);
            int shade = Mathf.Clamp(
                Mathf.RoundToInt((1.0f - sourceColor.R) * 3.0f), 0, 3);
            if (!priorityOnly || shade != 0)
            {
                DrawPixel(output, position + new Vector2(x, y), HudPalette[shade]);
            }
        }
    }

    internal (int SymbolTile, int DigitTile, Vector2 Position)?
        LevelOverlayForValidation(int item, bool isA)
    {
        if (_treasures == null || _inventory == null)
            return null;
        DisplayRecord display = _treasures.GetButtonDisplay(item, _inventory);
        int level = display.ExtraMode == 0
            ? _inventory.LevelForInventoryDisplay(display.TreasureId)
            : 0;
        return level > 0
            ? (0x1a, 0x10 + (level & 0x0f), isA ? new Vector2(56, 8) : new Vector2(16, 8))
            : null;
    }

    internal (int TensTile, int OnesTile, Vector2 Position)?
        QuantityOverlayForValidation(int item, bool isA)
    {
        if (_treasures == null || _inventory == null)
            return null;
        DisplayRecord display = _treasures.GetButtonDisplay(item, _inventory);
        if (display.ExtraMode != 1)
            return null;
        int amount = _inventory.TreasureQuantityDisplayValue(display.TreasureId);
        return (0x10 + ((amount >> 4) & 0x0f), 0x10 + (amount & 0x0f),
            isA ? new Vector2(56, 8) : new Vector2(16, 8));
    }

    internal object CaptureTasState(bool layoutVisible)
    {
        bool shown = layoutVisible && !_statusBarHidden;
        bool big = EquippedB == TreasureId.BiggoronSword;
        bool itemTilesVisible = shown && !big && _treasures is not null && _inventory is not null;
        var map = itemTilesVisible ? BuildStatusMap() : null;
        DisplayRecord? displayA = itemTilesVisible ? _treasures!.GetButtonDisplay(EquippedA, _inventory!) : null;
        DisplayRecord? displayB = itemTilesVisible ? _treasures!.GetButtonDisplay(EquippedB, _inventory!) : null;
        return new
        {
            mode = !layoutVisible ? "absent" : _statusBarHidden ? "hidden" : "visible",
            updates_enabled = layoutVisible ? (bool?)(_inventory?.RuntimeState.ReadField("wDontUpdateStatusBar") == 0) : null,
            displayed_health = layoutVisible ? (int?)HealthQuarters : null,
            displayed_money = layoutVisible ? (int?)Rupees : null,
            money_selector = layoutVisible && Currency.SelectorAddress >= 0
                ? (int?)_inventory?.RuntimeState.ReadWramByte(Currency.SelectorAddress) : null,
            key_count = shown && DungeonKeyDisplayActive ? (int?)_inventory?.GetDungeonSmallKeys(DungeonIndex) : null,
            item_a = displayA is { } a ? (int?)a.TreasureId : null,
            item_b = displayB is { } b ? (int?)b.TreasureId : null,
            item_a_tiles = displayA is { } itemA ? CaptureTasItemTiles(itemA, map!, true) : null,
            item_b_tiles = displayB is { } itemB ? CaptureTasItemTiles(itemB, map!, false) : null,
            layout = !shown ? null : big ? "biggoron" : MaxHealthQuarters >= 57 ? "extra_hearts" : "normal"
        };
    }

    internal static object AbsentTasState() => new
    {
        mode = "absent", updates_enabled = (bool?)null, displayed_health = (int?)null,
        displayed_money = (int?)null, money_selector = (int?)null, key_count = (int?)null,
        item_a = (int?)null, item_b = (int?)null, item_a_tiles = (string?)null, item_b_tiles = (string?)null, layout = (string?)null
    };

    private string CaptureTasItemTiles(DisplayRecord display, byte[] map, bool isA)
    {
        int offset = isA ? 0x27 + StatusBarLayout.ExtraHeartOffset(MaxHealthQuarters) : 0x22;
        Span<byte> pair = stackalloc byte[2] { map[offset], map[offset + 1] };
        Span<TreasureExtraTile> tiles = stackalloc TreasureExtraTile[4];
        int count = TreasureExtraTiles.Write(OracleAssetPack.GameFor(AssetRoot),
            display, _inventory!, true, tiles);
        foreach (var tile in tiles[..count])
            if (tile.Y == 0 && tile.X is 0 or 8) pair[tile.X >> 3] = (byte)tile.Tile;
        return Convert.ToHexStringLower(pair);
    }

    internal bool DungeonKeyDisplayActive =>
        DungeonIndex is >= 0 and < 16 && Currency.ShowsKeys(TilesetFlags);
    internal bool StatusBarHidden => _statusBarHidden;
    internal float HiddenStatusBarFadeAlphaForValidation =>
        _hiddenStatusBarFade.A;
    internal Color HiddenStatusBarBaseColorForValidation => HudPalette[2];
    internal Color HiddenStatusBarColorForValidation => HudPalette[2].Lerp(
        new Color(
            _hiddenStatusBarFade.R,
            _hiddenStatusBarFade.G,
            _hiddenStatusBarFade.B,
            1.0f),
        _hiddenStatusBarFade.A);

    internal byte StatusMapTileForValidation(int offset)
    {
        if (offset is < 0 or >= 64)
            throw new ArgumentOutOfRangeException(nameof(offset));
        return BuildStatusMap()[offset];
    }

    internal ulong ItemIconShadeHashForValidation(int sprite)
    {
        if (!ItemIconAtlas.Select(
                ItemIconAtlas.EquippedSprite(OracleAssetPack.GameFor(AssetRoot), sprite), _itemIcons1, _itemIcons2, _itemIcons3,
                out Image source, out int cell))
        {
            return 0;
        }
        return ItemIconAtlas.DecodedCellHash(source, cell);
    }

    private void DrawItemSprite(int sprite, int palette, Vector2 position, Image? output)
    {
        if (!ItemIconAtlas.Select(
            ItemIconAtlas.EquippedSprite(OracleAssetPack.GameFor(AssetRoot), sprite), _itemIcons1, _itemIcons2, _itemIcons3,
            out Image source, out int cell))
        {
            return;
        }

        palette = Mathf.Clamp(palette & 0x07, 0, 5);
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 8; x++)
        {
            int shade = OracleGraphicsData.ShadeFromPng(
                source.GetPixel(cell * 8 + x, y), out bool transparent);
            if (!transparent)
                DrawPixel(output, position + new Vector2(x, y), _itemPalettes[palette, shade]);
        }
    }

    private void DrawPixel(Image? output, Vector2 position, Color color)
    {
        if (output is null)
            DrawRect(new Rect2(position, Vector2.One), color);
        else
            output.SetPalettePixel((int)position.X, (int)position.Y, color);
    }

    // paletteData48e0, background palette 0 used by the status bar.
    private Color[] HudPalette =
    {
        GbcColor(0x0d, 0x01, 0x05),
        GbcColor(0x1d, 0x01, 0x03),
        GbcColor(0x1f, 0x1a, 0x11),
        GbcColor(0x00, 0x00, 0x00)
    };

    private static Color GbcColor(int r, int g, int b) => Color.Color8(
        (byte)Mathf.RoundToInt(r * 255.0f / 31.0f),
        (byte)Mathf.RoundToInt(g * 255.0f / 31.0f),
        (byte)Mathf.RoundToInt(b * 255.0f / 31.0f));
}
