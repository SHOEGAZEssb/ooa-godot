using static Oracles.OracleTileRenderer;
using static Oracles.OracleGraphicsData;

namespace Oracles;

/// <summary>Port-only labels using native file-menu capital strokes and panels.</summary>
internal sealed class NativeMenuPresentation(string assetRoot)
{
    private const int MapStride = 32;
    internal const int ShaderRowTop = 120;

    internal Texture2D BuildBackground(bool gameOver)
    {
        (byte[] map, byte[] flags) = FileMenuPresentation.BuildLayout(
            "map_save_menu_middle.bin", "flags_save_menu_middle.bin",
            "map_save_menu_bottom.bin", "flags_save_menu_bottom.bin",
            assetRoot: assetRoot, bottomLength: 128);

        Color[,] palette = LoadPalette(gameOver
            ? assetRoot + "menu/palette_file_erase_bg.bin"
            : assetRoot + "menu/palette_file_bg.bin");
        var sources = new List<
            (Image Image, int FirstTile, int Bank, bool Interleaved)>
        {
            (LoadPng(assetRoot + "gfx/gfx_hud.png"), 0x00, 0, false),
            (LoadPng(assetRoot + "gfx/gfx_hud.png"), 0x00, 1, false),
            (LoadPng(assetRoot + "menu/gfx_savescreen.png"),
                0x80, 1, true),
            (LoadPng(assetRoot + "menu/gfx_fileselect.png"), 0x20, 1, false)
        };
        if (gameOver)
        {
            // saveQuitMenu_state0 loads GFXH_SAVE_MENU_GFX at $8801 first,
            // then GFXH_GAME_OVER_GFX at the same address. gfx_gameover is
            // only $20 tiles long: it replaces the title tiles $80-$9f while
            // the option graphics $a0-$ff remain from gfx_savescreen.
            sources.Insert(
                3,
                (LoadPng(assetRoot + "menu/gfx_gameover.png"),
                    0x80, 1, true));
        }
        using Image output = Image.CreateEmpty(160, 144, false, Image.Format.Rgba8);
        for (int row = 0; row < 18; row++)
        for (int column = 0; column < 20; column++)
        {
            int offset = row * MapStride + column;
            int bank = flags[offset] >> 3 & 1;
            (Image Image, int FirstTile, int Bank, bool Interleaved)? selected = null;
            foreach (var source in sources)
            {
                int count = source.Image.GetWidth() / 8 * (source.Image.GetHeight() / 8);
                if (source.Bank == bank && map[offset] >= source.FirstTile &&
                    map[offset] < source.FirstTile + count)
                    selected = source;
            }
            if (selected is not { } tileSource)
                continue;
            DrawBackgroundTile(output, tileSource.Image, map[offset] - tileSource.FirstTile,
                flags[offset], palette, column * 8, row * 8, tileSource.Interleaved);
        }
        return ImageTexture.CreateFromImage(output);
    }

    internal Texture2D BuildOptionsButton()
    {
        using Texture2D background = BuildBackground(gameOver: false);
        using Image original = background.GetImage();
        using Image panel = Image.CreateEmpty(160, 16, false, Image.Format.Rgba8);
        DrawChoice(panel, original, "OPTIONS", 0);
        using Image button = panel.GetRegion(new Rect2I(32, 0, 96, 16));
        // the save-screen row includes three backdrop pixels above the wood.
        button.FillRect(new Rect2I(0, 0, 96, 3), Colors.Transparent);
        return ImageTexture.CreateFromImage(button);
    }

    internal Texture2D BuildSave(Image original)
    {
        using Image output = ClearChoices(original);
        for (int row = 0; row < 3; row++)
            output.BlitRect(original, new Rect2I(32, 56 + row * 24, 96, 16),
                new Vector2I(32, 48 + row * 24));
        DrawChoice(output, original, "OPTIONS", 120);
        return ImageTexture.CreateFromImage(output);
    }

    internal Texture2D BuildOptions(Image original, bool noclip, bool overlay, bool hudBottom)
    {
        using Image output = ClearOptions(original);
        DrawChoice(output, original, noclip ? "NOCLIP: ON" : "NOCLIP: OFF", 48, left: 44);
        DrawChoice(output, original, overlay ? "ROOM ID: ON" : "ROOM ID: OFF", 72, left: 44);
        DrawChoice(output, original, hudBottom ? "HUD: BOTTOM" : "HUD: TOP", 96, left: 40);
        return ImageTexture.CreateFromImage(output);
    }

    internal Texture2D BuildShaderRow(Image original, ScreenShader shader)
    {
        string value = shader switch
        {
            ScreenShader.None => "NONE",
            ScreenShader.GameBoyColor => "GBC",
            ScreenShader.Lcd => "LCD",
            ScreenShader.GameBoy => "GB",
            _ => throw new ArgumentOutOfRangeException(nameof(shader))
        };
        using Image panel = Image.CreateEmpty(160, 16, false, Image.Format.Rgba8);
        DrawChoice(panel, original, $"SHADER:{value}", 0, left: 40);
        return ImageTexture.CreateFromImage(panel);
    }

    internal Texture2D BuildSaveTransfer()
    {
        using Texture2D background = BuildBackground(gameOver: false);
        using Image original = background.GetImage();
        using Image output = ClearOptions(original);
        string[] choices = { "", "IMPORT", "EXPORT", "RETURN" };
        for (int row = 0; row < choices.Length; row++)
            DrawChoice(output, original, choices[row], 48 + row * 24);
        Image sprites = LoadPng(assetRoot + "menu/spr_fileselect_decorations.png");
        Color[,] palette = LoadPalette(assetRoot + "menu/palette_file_sprites.bin");
        foreach (MenuOamPart part in FileMenuPresentation.LoadOam(assetRoot)["decorations"])
        {
            Texture2D cell = GetOamCellTexture(sprites, part.Tile - 0x20, (byte)part.Attributes,
                palette, sourceGrayscaleInverted: false);
            using Image image = cell.GetImage();
            output.BlendRect(image, new Rect2I(0, 0, 8, 16), (Vector2I)FileMenuPresentation.OamScreenPosition(part));
        }
        return ImageTexture.CreateFromImage(output);
    }

    private Image ClearOptions(Image original)
    {
        Image output = ClearChoices(original);
        // retain the title's native top/bottom edges, replacing only its text.
        for (int y = 9; y < 23; y++)
        for (int x = 48; x < 112; x++)
            output.SetPixel(x, y, original.GetPixel(112 + x % 8, y));
        DrawWord(output, "OPTIONS", 8, title: true);
        return output;
    }

    private Image ClearChoices(Image original)
    {
        Image output = (Image)original.Duplicate();
        output.FillRect(new Rect2I(32, 56, 96, 64), original.GetPixel(80, 48));
        return output;
    }

    private void DrawChoice(Image output, Image original, string text, int top, int? left = null)
    {
        // copy both ends of the actual CONTINUE plank. Only its letter area
        // needs blank wood; do not repeat a left end-cap across the whole row.
        output.BlitRect(original, new Rect2I(32, 56, 96, 16), new Vector2I(32, top));
        for (int y = 3; y < 16; y++)
        for (int x = 16; x < 80; x++)
            output.SetPixel(32 + x, top + y, original.GetPixel(112 + x % 15, 56 + y));
        DrawWord(output, text, top, left: left);
    }

    private void DrawWord(Image output, string text, int top, bool title = false, int? left = null)
    {
        int pen = left ?? (160 - text.Sum(c => Cell(c).Width + 2)) / 2;
        Color[,] palette = LoadPalette(assetRoot + "menu/palette_file_bg.bin");
        foreach (char letter in text)
        {
            var cell = Cell(letter);
            if (letter == ':')
            {
                // two two-pixel dots, matching the native capitals' stroke.
                for (int y = 0; y < 2; y++)
                for (int x = 0; x < 2; x++)
                {
                    output.SetPalettePixel(pen + 1 + x, top + 6 + y, palette[3, 3]);
                    output.SetPalettePixel(pen + 1 + x, top + 11 + y, palette[3, 3]);
                }
            }
            else if (letter != ' ')
            {
                Image sheet = LoadPng(assetRoot + $"menu/{cell.Sheet}.png");
                for (int y = 0; y < 11; y++)
                for (int x = 0; x < cell.Width; x++)
                {
                    // M and R have a duplicated vertical-stem row in their
                    // twelve-row source. Remove only that row, not a cap.
                    int sy = cell.Y + y + (cell.Header && y >= 4 ? 1 : 0);
                    Color pixel = sheet.GetPixel(cell.X + x, sy);
                    bool ink = TwoBitShade(pixel) == 3;
                    // L/F reuse E's exact stem and bars. D uses O's bowl with
                    // a straight left stem. These extension letters keep the
                    // same eleven-row baseline and two-pixel stroke throughout.
                    if (letter == 'L') ink &= x < 2 || y >= 9;
                    if (letter == 'F') ink &= x < 2 || y < 9;
                    if (letter == 'D') ink |= x < 2;
                    if (letter == 'A') ink = y < 2 ? x is > 0 and < 5 : x < 2 || x >= 4 || y is 5 or 6;
                    if (letter == 'G') ink |= (y is 5 or 6 && x >= 3) || (y >= 6 && y < 9 && x >= 4);
                    if (letter == 'H') ink = x < 2 || x >= 4 || y is 4 or 5;
                    if (letter == 'U') ink = y < 9 ? x < 2 || x >= 4 : ink;
                    if (letter == 'B') ink = x < 2 || (y is 0 or 1 or 4 or 5 or 9 or 10 ? x < 5 : x >= 4);
                    if (letter == 'X')
                    {
                        int inset = Math.Min(y, 10 - y) / 2;
                        ink = x >= inset && x < inset + 2 || x >= 4 - inset && x < 6 - inset;
                    }
                    // leave the panel grain continuous instead of pasting
                    // rectangular wood fragments from unrelated letter sheets.
                    if (ink)
                        output.SetPalettePixel(pen + 2 + x, top + 4 + y - (title ? 2 : 0), palette[3, 3]);
                }
            }
            pen += cell.Width + 2;
        }
    }

    private (string Sheet, int X, int Y, int Width, bool Header) Cell(char c) => c switch
    {
        ' ' or ':' => ("", 0, 0, 2, false),
        'C' or 'G' => ("gfx_savescreen", 18, 20, 6, false),
        'O' or 'D' or 'U' or 'B' => ("gfx_savescreen", 26, 20, 6, false),
        'N' or 'H' or 'X' or 'A' => ("gfx_savescreen", 34, 20, 6, false),
        'T' => ("gfx_savescreen", 42, 20, 6, false),
        'I' => ("gfx_savescreen", 50, 20, 2, false),
        'S' => ("gfx_savescreen", 106, 20, 6, false),
        'P' => ("gfx_copy", 25, 4, 6, false),
        'R' => ("gfx_copywhatwhere", 102, 2, 6, true),
        'M' => ("gfx_name", 21, 2, 7, true),
        'E' or 'L' or 'F' => ("gfx_savescreen", 70, 20, 6, false),
        _ => throw new InvalidOperationException($"No native file-menu letter cell for '{c}'.")
    };
}
