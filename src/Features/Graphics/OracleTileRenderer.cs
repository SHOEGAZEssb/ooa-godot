
namespace Oracles;

/// <summary>Shared 8x8 background and 8x16 OAM tile addressing/rendering.</summary>
internal static class OracleTileRenderer
{
    // Both menu scrolls use an SCX-shifted background up to the window
    // edge, followed by the window's first column. WX runs from $9f to $07.
    internal const int MenuScrollWidth = 0x9f - 0x07;
    internal static void BlitMenuScroll(Image output, Image background, Image window,
        int windowEdge, int firstLine, int endLine)
    {
        int height = endLine - firstLine;
        if (windowEdge > 0)
            output.BlitRect(background, new Rect2I(MenuScrollWidth - windowEdge, firstLine, windowEdge, height),
                new Vector2I(0, firstLine));
        output.BlitRect(window, new Rect2I(0, firstLine, OracleRoomData.ViewportWidth - windowEdge, height),
            new Vector2I(windowEdge, firstLine));
    }

    public static bool TrySelectVramTile(
        ReadOnlySpan<OracleVramSource> sources,
        int tile,
        out OracleVramSource selected,
        out int sourceTile)
    {
        // Later uploads overwrite earlier tiles in the same bank.
        for (int index = sources.Length - 1; index >= 0; index--)
        {
            ref readonly var candidate = ref sources[index];
            int relative = tile - candidate.FirstTile;
            if ((uint)relative >= candidate.TileCount) continue;
            selected = candidate;
            sourceTile = relative;
            return true;
        }
        selected = default;
        sourceTile = 0;
        return false;
    }

    public static bool TryGetVramPixel(
        ReadOnlySpan<OracleVramSource> sources,
        int tile,
        int x,
        int y,
        out Color pixel,
        out bool spriteEncoding)
    {
        if (!TrySelectVramTile(sources, tile, out OracleVramSource source,
            out int sourceTile))
        {
            pixel = Colors.Transparent;
            spriteEncoding = false;
            return false;
        }
        Vector2I origin = SourceTileOrigin(source.Pixels.Width, sourceTile, source.Interleaved);
        pixel = source.Pixels.GetPixel(origin.X + x, origin.Y + y);
        spriteEncoding = source.SpriteEncoding;
        return true;
    }

    public static Texture2D BuildMonochromeFontTexture(string path) =>
        OracleGraphicsCache.LoadMonochromeFont(path);

    internal static byte[] CopyTextCharacterGraphics(ReadOnlySpan<byte> characters,byte fontXor, string assetRoot)
    {
        // bank0.s:copyTextCharacterGfx, English font (C bit0 clear).
        // gfx_font_start is gfx_font-$e0 because m_GfxDataSimple omits the
        // PNG's first fourteen blank cells from the ROM. The PNG retains them.
        Image font=OracleGraphicsCache.LoadImage(assetRoot + "gfx/gfx_font.png");
        OracleImagePixels fontPixels = OracleGraphicsCache.GetImagePixels(font);
        byte[] pixels=fontPixels.RgbaPixels!,output=new byte[characters.Length*32];
        for(int index=0;index<characters.Length;index++)
        {
            int character=characters[index]<0x0e?0x20:characters[index];
            var origin=SourceTileOrigin(fontPixels.Width,character*2,interleaved:true);
            for(int y=0;y<16;y++)
            {
                byte row=0;for(int x=0;x<8;x++)if(pixels[((origin.Y+y)*fontPixels.Width+origin.X+x)*4]<128)row|=(byte)(0x80>>x);
                output[index*32+y*2]=output[index*32+y*2+1]=(byte)(row^fontXor);
            }
        }
        return output;
    }

    internal static Texture2D BuildMonochromeFontTexture(Image source) =>
        BuildMonochromeFontTexture(source, out _);

    internal static Texture2D BuildMonochromeFontTexture(Image source, out byte[] pixels)
    {
        if (source.GetFormat() != Image.Format.Rgba8)
            throw new ArgumentException("Monochrome fonts require an RGBA8 source image.", nameof(source));
        // GetData returns a copy: preserve the shared source and upload once.
        pixels = source.GetData();
        for (int offset = 0; offset < pixels.Length; offset += 4)
        {
            byte value = pixels[offset] > 127 ? (byte)255 : (byte)0;
            // Colors.Transparent retains white RGB beneath alpha zero.
            pixels[offset] = 255;
            pixels[offset + 1] = 255;
            pixels[offset + 2] = 255;
            pixels[offset + 3] = value;
        }
        using Image output = Image.CreateFromData(
            source.GetWidth(), source.GetHeight(), false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(output);
    }

    public static Texture2D BuildTileMapTexture(
        byte[] map,
        byte[] flags,
        OracleVramTileMap tiles,
        Color[,] palettes,
        int columns = 32,
        int rows = 18,
        Func<byte, byte, int>? missingTileShade = null)
    {
        int required = columns * rows;
        if (map.Length != required || flags.Length != required)
        {
            throw new ArgumentException(
                $"A {columns}x{rows} tilemap requires {required} map and flag bytes.");
        }
        int width = columns * 8;
        byte[] pixels = new byte[width * rows * 8 * 4];
        // sources and palette snapshots belong to this draw:
        // frontend animation can replace tiles or mutate their graphics.
        using Image colors = Image.CreateEmpty(4, palettes.GetLength(0), false, Image.Format.Rgba8);
        for (int palette = 0; palette < palettes.GetLength(0); palette++)
        for (int shade = 0; shade < 4; shade++)
            colors.SetPalettePixel(shade, palette, palettes[palette, shade]);
        byte[] palettePixels = colors.GetData();
        var sources = new Dictionary<Image, (byte[] Shades, int Width)>();
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            int offset = row * columns + column;
            byte attributes = flags[offset];
            if (!tiles.TryResolve(
                (attributes >> 3) & 1, map[offset],
                out Image source, out int sourceTile))
            {
                if (missingTileShade is not null)
                {
                    int blank = ((attributes & 7) * 4 + missingTileShade(map[offset], attributes)) * 4;
                    for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        palettePixels.AsSpan(blank, 4).CopyTo(pixels.AsSpan(
                            ((row * 8 + y) * width + column * 8 + x) * 4, 4));
                }
                continue;
            }
            if (!sources.TryGetValue(source, out var captured))
            {
                captured = (CaptureBackgroundShades(source), source.GetWidth());
                sources.Add(source, captured);
            }
            int sourceColumns = captured.Width / 8;
            int sourceX = sourceTile % sourceColumns * 8;
            int sourceY = sourceTile / sourceColumns * 8;
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int readX = sourceX + ((attributes & 0x20) != 0 ? 7 - x : x);
                int readY = sourceY + ((attributes & 0x40) != 0 ? 7 - y : y);
                int shade = captured.Shades[readY * captured.Width + readX];
                int paletteOffset = ((attributes & 7) * 4 + shade) * 4;
                int outputOffset = ((row * 8 + y) * width + column * 8 + x) * 4;
                palettePixels.AsSpan(paletteOffset, 4).CopyTo(pixels.AsSpan(outputOffset, 4));
            }
        }
        using Image output = Image.CreateFromData(width, rows * 8, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(output);
    }

    private static byte[] CaptureBackgroundShades(Image source) => CapturePaletteShades(source, false);

    internal static byte[] CapturePaletteShades(Image source, bool spriteEncoding)
    {
        int width = source.GetWidth();
        int height = source.GetHeight();
        byte[] shades = new byte[width * height];
        if (source.GetFormat() == Image.Format.Rgba8)
        {
            byte[] rgba = source.GetData();
            for (int pixel = 0; pixel < shades.Length; pixel++)
                shades[pixel] = (byte)(((spriteEncoding ? rgba[pixel * 4] : 255 - rgba[pixel * 4]) + 42) / 85);
        }
        else
        {
            // preserve the original float threshold for non-RGBA8 images;
            // quantizing them first could change a shade at its boundary.
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                shades[y * width + x] = (byte)OracleGraphicsData.PaletteShade(source.GetPixel(x, y), spriteEncoding);
        }
        return shades;
    }

    public static Texture2D GetOamCellTexture(
        Image source,
        int tile,
        byte flags,
        Color[,] palettes,
        bool sourceGrayscaleInverted = true)
    {
        int paletteIndex = flags & 7;
        var palette = new Color[4];
        for (int shade = 0; shade < palette.Length; shade++)
            palette[shade] = palettes[paletteIndex, shade];
        return OracleGraphicsCache.GetOrCreateOamCell(
            source, tile, flags, palette, sourceGrayscaleInverted,
            () => BuildOamCellTexture(
                source, tile, flags, palette, sourceGrayscaleInverted));
    }

    public static void DrawTileToImage(
        Image output,
        Image source,
        int sourceTile,
        byte flags,
        Color[,] palette,
        int destinationX,
        int destinationY,
        bool interleaved = false,
        bool spriteEncoding = false)
    {
        Vector2I origin = SourceTileOrigin(source, sourceTile, interleaved);
        bool flipX = (flags & 0x20) != 0;
        bool flipY = (flags & 0x40) != 0;
        int paletteIndex = flags & 7;
        int right = Math.Min(8, output.GetWidth() - destinationX);
        int bottom = Math.Min(8, output.GetHeight() - destinationY);
        for (int y = Math.Max(0, -destinationY); y < bottom; y++)
        for (int x = Math.Max(0, -destinationX); x < right; x++)
        {
            Color pixel = source.GetPixel(
                origin.X + (flipX ? 7 - x : x),
                origin.Y + (flipY ? 7 - y : y));
            output.SetPalettePixel(destinationX + x, destinationY + y,
                palette[paletteIndex,
                    OracleGraphicsData.PaletteShade(pixel, spriteEncoding)]);
        }
    }

    public static void DrawBackgroundTile(
        Image output,
        Image source,
        int sourceTile,
        byte flags,
        Color[,] palette,
        int destinationX,
        int destinationY,
        bool interleaved = false) =>
        DrawTileToImage(output, source, sourceTile, flags, palette,
            destinationX, destinationY, interleaved);

    public static void DrawOamTile(
        Node2D canvas,
        Image source,
        int tileBase,
        int tile,
        int paletteIndex,
        Vector2 position,
        bool flipX,
        bool flipY,
        Color[,] palette,
        bool inverted = true)
    {
        int sourceTile = tile - tileBase;
        int columns = source.GetWidth() / 8;
        int cell = sourceTile / 2;
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 8; x++)
        {
            int sy = flipY ? 15 - y : y;
            Color pixel = source.GetPixel(
                cell % columns * 8 + (flipX ? 7 - x : x),
                cell / columns * 16 + sy);
            int shade = OracleGraphicsData.TwoBitShade(pixel);
            int color = inverted ? 3 - shade : shade;
            if (pixel.A < 0.1f || color == 0)
                continue;
            canvas.DrawRect(
                new Rect2(position + new Vector2(x, y), Vector2.One),
                palette[paletteIndex, color]);
        }
    }

    private static Texture2D BuildOamCellTexture(
        Image source,
        int tile,
        byte flags,
        Color[] palette,
        bool sourceGrayscaleInverted)
    {
        bool flipX = (flags & 0x20) != 0;
        bool flipY = (flags & 0x40) != 0;
        OracleImagePixels pixels = OracleGraphicsCache.GetImagePixels(source);
        int columns = pixels.Width / 8;
        // the hardware OAM tile field is one byte, but callers may add an
        // imported source-sheet offset before reaching this renderer. Clear
        // only the 8x16 pairing bit so offsets such as spr_link+$1c00 retain
        // their high tile-address bits.
        int cell = (tile & ~1) / 2;
        var output = new OracleImageCanvas(8, 16);
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 8; x++)
        {
            Color pixel = pixels.GetPixel(
                cell % columns * 8 + (flipX ? 7 - x : x),
                cell / columns * 16 + (flipY ? 15 - y : y));
            int shade = OracleGraphicsData.TwoBitShade(pixel);
            int color = sourceGrayscaleInverted ? 3 - shade : shade;
            if (pixel.A >= 0.1f && color != 0)
                output.SetPixel(x, y, palette[color]);
        }
        using Image image = output.ToImage();
        return ImageTexture.CreateFromImage(image);
    }

    internal static Vector2I SourceTileOrigin(Image source, int sourceTile, bool interleaved) =>
        SourceTileOrigin(source.GetWidth(), sourceTile, interleaved);

    internal static Vector2I SourceTileOrigin(int width, int sourceTile, bool interleaved)
    {
        int columns = width / 8;
        if (!interleaved)
            return new Vector2I(sourceTile % columns * 8, sourceTile / columns * 8);
        int cell = sourceTile / 2;
        return new Vector2I(
            cell % columns * 8,
            cell / columns * 16 + (sourceTile & 1) * 8);
    }
}

internal readonly record struct OracleVramSource(
    int FirstTile,
    Image Image,
    bool Interleaved,
    bool SpriteEncoding = false)
{
    // Inventory and ring banks bind fixed uploaded sheets, including the
    // already filled blank text sheet. Live room VRAM uses OracleVramTileMap.
    internal OracleImagePixels Pixels { get; } = OracleGraphicsCache.GetImagePixels(Image);
    internal int TileCount => Pixels.Width / 8 * (Pixels.Height / 8);
}

internal sealed class OracleVramTileMap
{
    private readonly (Image? Source, int Tile)[,] _tiles = new (Image?, int)[2, 256];

    internal void Map(Image source, int destination, int bank)
    {
        if ((uint)bank >= 2)
            throw new ArgumentOutOfRangeException(nameof(bank));
        int firstTile = destination >= 0x9000
            ? (destination - 0x9000) / 16
            : 0x80 + (destination - 0x8800) / 16;
        int count = source.GetWidth() / 8 * (source.GetHeight() / 8);
        for (int tile = 0; tile < count; tile++)
            _tiles[bank, (firstTile + tile) & 0xff] = (source, tile);
    }

    internal void MapTile(
        Image source,
        int sourceTile,
        int destinationTile,
        int bank)
    {
        if ((uint)bank >= 2)
            throw new ArgumentOutOfRangeException(nameof(bank));
        int count = source.GetWidth() / 8 * (source.GetHeight() / 8);
        if ((uint)sourceTile >= count)
            throw new ArgumentOutOfRangeException(nameof(sourceTile));
        if ((uint)destinationTile >= 256)
            throw new ArgumentOutOfRangeException(nameof(destinationTile));
        _tiles[bank, destinationTile] = (source, sourceTile);
    }

    internal bool TryResolve(
        int bank,
        int tile,
        out Image source,
        out int sourceTile)
    {
        (Image? found, int foundTile) = _tiles[bank, tile & 0xff];
        if (found is null)
        {
            source = null!;
            sourceTile = 0;
            return false;
        }
        source = found;
        sourceTile = foundTile;
        return true;
    }
}
