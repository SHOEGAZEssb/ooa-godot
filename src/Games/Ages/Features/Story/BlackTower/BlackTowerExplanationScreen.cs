using static Oracles.OracleGraphicsData;

namespace Oracles;

/// <summary>Renders the imported Black Tower explanation stage and OAM.</summary>
internal partial class BlackTowerExplanationScreen : Control
{
    private const string Root = AgesGameContent.AssetRoot + "cutscenes/";
    private readonly BlackTowerEntranceEventDatabase _database;
    private readonly IReadOnlyList<OamRecord> _oam;
    private readonly Texture2D _background;
    private readonly Image _sprites;
    private readonly int _stage;
    private readonly Texture2D? _completedTop;
    private int _scrollY;
    private bool _topLoaded;
    private bool _flashWhite;

    internal Texture2D Background => _background;

    public BlackTowerExplanationScreen(
        BlackTowerEntranceEventDatabase database,
        int stage = 0)
    {
        _database = database;
        _stage = stage;
        _scrollY = database.Record.ScreenOffsetY;
        Name = "BlackTowerExplanationScreen";
        Size = new Vector2(OracleRoomData.ViewportWidth, OracleRoomData.ScreenHeight);
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = ScreenDrawPriority.StoryScreenZIndex;
        _oam = database.OamForStage(stage);
        _background = BuildBackground(database.BackgroundPalettes, stage);
        if (stage == 2)
            _completedTop = BuildCompletedTop(database.BackgroundPalettes);
        _sprites = OracleGraphicsCache.LoadImage(
            Root + "spr_black_tower_scene.png");
    }

    internal void SetFlashWhite(bool white)
    {
        if (_flashWhite == white)
            return;
        _flashWhite = white;
        QueueRedraw();
    }

    internal void SetTowerScroll(int scrollY, bool topLoaded = false)
    {
        if (_stage is not (1 or 2) || scrollY is < 0 or > 0xff || topLoaded && _stage != 2)
            throw new InvalidOperationException($"Black Tower stage {_stage}: invalid completed-tower SCY ${scrollY:x2}.");
        _scrollY = scrollY;
        _topLoaded = topLoaded;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_stage is 1 or 2)
        {
            // the original 32x32 BG map wraps at y=$100. At SCY=0,
            // UNCMP_GFXH_34 replaces its final eight rows with the tower top.
            DrawTexture(_background, new Vector2(0, -_scrollY));
            DrawTexture(_background, new Vector2(0, 256 - _scrollY));
            if (_topLoaded)
                DrawTexture(_completedTop!, new Vector2(0, 192 - _scrollY));
            if (_stage == 2)
            {
                if (_scrollY < 0x71) DrawOam(_database.Stage1Oam, start: 0, count: 16);
                else DrawOam(_database.Stage2BaseOam, start: 0, count: 10);
            }
        }
        else
            DrawTexture(_background, Vector2.Zero);
        DrawOam(_oam, 0, _oam.Count);
        if (_flashWhite)
            DrawRect(new Rect2(Vector2.Zero, Size), Colors.White);
    }

    private void DrawOam(IReadOnlyList<OamRecord> records, int start, int count)
    {
        for (int index = start + count - 1; index >= start; index--)
        {
            OamRecord oam = records[index];
            // func_6f44 supplies b=-SCY ($90 for SCY=$70). OAM coordinates
            // wrap as bytes before the hardware's x-8/y-16 origin offsets.
            int rawY = (oam.Y - _scrollY) & 0xff;
            Vector2 position = new(oam.X - 8, rawY - 16);
            if (position.X <= -8 || position.X >= OracleRoomData.ViewportWidth ||
                position.Y <= -16 || position.Y >= OracleRoomData.ScreenHeight)
                continue;
            DrawTexture(SpriteTexture(oam), position);
        }
    }

    private Texture2D SpriteTexture(OamRecord oam) =>
        OracleTileRenderer.GetOamCellTexture(
            _sprites, oam.Tile, (byte)oam.Flags, _database.SpritePalettes);

    private static Texture2D BuildBackground(Color[,] palettes, int stage)
    {
        byte[] topMap;
        byte[] topFlags;
        if (stage == 0)
        {
            topMap = ReadBytes(Root + "map_black_tower_stage_1.bin", 384);
            topFlags = ReadBytes(Root + "flags_black_tower_stage_1.bin", 384);
        }
        else if (stage is 1 or 2)
        {
            // Both progressing tower views use source 32x32 BG memory.
            // Stage 1's layout starts at $9840, stage 2's at $9800;
            // middle and base occupy the same locations in both.
            byte[] fullMap = new byte[1024];
            byte[] fullFlags = new byte[1024];
            string layout = stage == 1 ? "stage_2" : "stage_3_middle";
            int layoutBytes = stage == 1 ? 416 : 480;
            int layoutOffset = stage == 1 ? 64 : 0;
            Array.Copy(ReadBytes(Root + $"map_black_tower_{layout}.bin", layoutBytes), 0, fullMap, layoutOffset, layoutBytes);
            Array.Copy(ReadBytes(Root + $"flags_black_tower_{layout}.bin", layoutBytes), 0, fullFlags, layoutOffset, layoutBytes);
            Array.Copy(ReadBytes(Root + "map_black_tower_middle.bin", 352), 0, fullMap, 480, 352);
            Array.Copy(ReadBytes(Root + "flags_black_tower_middle.bin", 352), 0, fullFlags, 480, 352);
            Array.Copy(ReadBytes(Root + "map_black_tower_base.bin", 192), 0, fullMap, 832, 192);
            Array.Copy(ReadBytes(Root + "flags_black_tower_base.bin", 192), 0, fullFlags, 832, 192);
            return BuildTexture(fullMap, fullFlags, palettes);
        }
        else
        {
            throw new InvalidOperationException(
                $"Black Tower explanation stage {stage} is not imported.");
        }
        byte[] baseMap = ReadBytes(Root + "map_black_tower_base.bin", 192);
        byte[] baseFlags = ReadBytes(Root + "flags_black_tower_base.bin", 192);
        byte[] map = new byte[576];
        byte[] flags = new byte[576];
        Array.Copy(topMap, map, topMap.Length);
        Array.Copy(baseMap, 0, map, topMap.Length, baseMap.Length);
        Array.Copy(topFlags, flags, topFlags.Length);
        Array.Copy(baseFlags, 0, flags, topFlags.Length, baseFlags.Length);

        return BuildTexture(map, flags, palettes);
    }

    private static Texture2D BuildCompletedTop(Color[,] palettes) => BuildTexture(
        ReadBytes(Root + "map_black_tower_stage_3_top.bin", 256),
        ReadBytes(Root + "flags_black_tower_stage_3_top.bin", 256), palettes);

    private static Texture2D BuildTexture(byte[] map, byte[] flags, Color[,] palettes)
    {
        var tiles = new OracleVramTileMap();
        tiles.Map(OracleGraphicsCache.LoadImage(
            Root + "gfx_black_tower_scene_1.png"), 0x8800, 0);
        tiles.Map(OracleGraphicsCache.LoadImage(
            Root + "gfx_black_tower_scene_2.png"), 0x9000, 0);
        tiles.Map(OracleGraphicsCache.LoadImage(
            Root + "gfx_black_tower_scene_3.png"), 0x8800, 1);
        tiles.Map(OracleGraphicsCache.LoadImage(
            Root + "gfx_black_tower_scene_4.png"), 0x9000, 1);
        return OracleTileRenderer.BuildTileMapTexture(
            map, flags, tiles, palettes, rows: map.Length / 32);
    }
}
