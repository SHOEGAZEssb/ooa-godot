using static Oracles.OracleGraphicsData;

namespace Oracles;

/// <summary>Renders GFXH_NAYRU_SINGING_CUTSCENE and bank3f.oamData_7249.</summary>
public partial class NayruSingingScreen : Control
{
    private const int WhiteFadeStartOffset = 0x20;
    private const int FastWhiteFadeSpeed = 3;
    private readonly ShaderMaterial _paletteMaterial;
    private readonly Texture2D _background;
    private readonly Image _sprites;
    private readonly NayruIntroEventDatabase _database;
    private int _scrollX;

    public int ScrollX => _scrollX;
    internal int WhiteFadeOffset { get; private set; }
    internal Texture2D Background => _background;

    public NayruSingingScreen(NayruIntroEventDatabase database)
    {
        _database = database;
        Name = "NayruSingingScreen";
        Size = new Vector2(OracleRoomData.ViewportWidth, OracleRoomData.ViewportHeight);
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = ScreenDrawPriority.StoryScreenZIndex;
        // PALH_95 uses the same GBA-mode palette upload as the title and file select.
        _paletteMaterial = FrontendPaletteMaterial.Create();
        Material = _paletteMaterial;
        SetWhiteFade(0, fadeIn: true);
        _background = BuildBackground(database.SingingBackgroundPalettes);
        _sprites = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + "cutscenes/spr_nayru_singing_cutscene.png");
    }

    public void SetScrollX(int scrollX)
    {
        _scrollX = Math.Clamp(scrollX, 0, 40);
        QueueRedraw();
    }

    internal void SetWhiteFade(int elapsedUpdates, bool fadeIn)
    {
        int delta = elapsedUpdates * FastWhiteFadeSpeed;
        // the subtract borrows on the final update without uploading a new
        // palette; PALH_95 therefore stays at +$02 until the next fade.
        int offset = fadeIn
            ? Math.Max(WhiteFadeStartOffset % FastWhiteFadeSpeed, WhiteFadeStartOffset - delta)
            : delta;
        WhiteFadeOffset = Math.Min(WhiteFadeStartOffset - 1, offset);
        _paletteMaterial.SetShaderParameter("fade_offset", WhiteFadeOffset);
    }

    public override void _Draw()
    {
        DrawTexture(_background, new Vector2(-_scrollX, 0));
        // lower OAM indices cover later entries, so draw in reverse order.
        for (int index = _database.SingingOam.Count - 1; index >= 0; index--)
        {
            SingingOamRecord oam = _database.SingingOam[index];
            Vector2 position = new(oam.X - 8 - _scrollX, oam.Y - 16);
            if (position.X <= -8 || position.X >= OracleRoomData.ViewportWidth ||
                position.Y <= -16 || position.Y >= OracleRoomData.ViewportHeight)
                continue;
            DrawTexture(SpriteTexture(oam), position);
        }
    }

    private Texture2D SpriteTexture(SingingOamRecord oam) =>
        OracleTileRenderer.GetOamCellTexture(
            _sprites, oam.Tile, (byte)oam.Flags,
            _database.SingingSpritePalettes);

    private static Texture2D BuildBackground(Color[,] palettes)
    {
        byte[] map = ReadBytes(
            AgesGameContent.AssetRoot + "cutscenes/map_nayru_singing_cutscene.bin", 576);
        byte[] flags = ReadBytes(
            AgesGameContent.AssetRoot + "cutscenes/flags_nayru_singing_cutscene.bin", 576);
        var tiles = new OracleVramTileMap();
        tiles.Map(OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + "cutscenes/gfx_nayru_singing_cutscene_1.png"), 0x8800, 0);
        tiles.Map(OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + "cutscenes/gfx_nayru_singing_cutscene_2.png"), 0x9000, 0);
        tiles.Map(OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + "cutscenes/gfx_nayru_singing_cutscene_3.png"), 0x8800, 1);
        return OracleTileRenderer.BuildTileMapTexture(
            map, flags, tiles, palettes);
    }

}
