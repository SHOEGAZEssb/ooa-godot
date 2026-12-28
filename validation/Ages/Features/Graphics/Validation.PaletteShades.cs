
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static Color ExpectedRgba8(Color color)
    {
        static float Channel(float value) => MathF.Floor(Math.Clamp(value, 0f, 1f) * 255f) / 255f;
        return new Color(Channel(color.R), Channel(color.G), Channel(color.B), Channel(color.A));
    }

    [Godot.IgnoreMember]
    private static void ValidateBulkPaletteShades()
    {
        using Image native = Image.CreateEmpty(32, 1, false, Image.Format.Rgba8);
        var canvas = new OracleImageCanvas(32, 1);
        for (int level = 0; level < 32; level++)
        {
            Color color = new(level / 31f, (31 - level) / 31f, level / 31f, level / 31f);
            native.SetPalettePixel(level, 0, color);
            canvas.SetPixel(level, 0, color);
        }
        using Image managed = canvas.ToImage();
        foreach (Image image in new[] { native, managed })
        {
            byte[] pixels = image.GetData();
            for (int level = 0; level < 32; level++)
            {
                int expected = level * 255 / 31;
                int offset = level * 4;
                FailIf(pixels[offset] != expected || pixels[offset + 1] != (31 - level) * 255 / 31 ||
                    pixels[offset + 2] != expected || pixels[offset + 3] != expected,
                    $"RGBA8 palette conversion changed at 5-bit level ${level:x2}.");
            }
        }

        using Image source = Image.CreateEmpty(256, 1, false, Image.Format.Rgba8);
        for (int red = 0; red < 256; red++)
            source.SetPixel(red, 0, new Color(red / 255f, 0.25f, 0.75f, red % 2));
        Check();
        source.SetPixel(0, 0, Colors.White);
        source.SetPixel(255, 0, Colors.Black);
        Check(); // snapshots must observe replaced graphics, rather than cache stale bytes.

        using Image floating = Image.CreateEmpty(9, 1, false, Image.Format.Rgbaf);
        float[] reds = [-0.1f, 0, 1 / 6f, 0.49999f, 0.5f, 0.50001f, 5 / 6f, 1, 1.1f];
        for (int index = 0; index < reds.Length; index++) floating.SetPixel(index, 0, new Color(reds[index], 0, 0));
        foreach (bool sprite in new[] { false, true })
        {
            byte[] shades = OracleTileRenderer.CapturePaletteShades(floating, sprite);
            for (int index = 0; index < reds.Length; index++)
                FailIf(shades[index] != OracleGraphicsData.PaletteShade(floating.GetPixel(index, 0), sprite),
                    $"Bulk shade conversion changed float thresholds or clamping at {reds[index]} (sprite={sprite}).");
        }

        using Image tile = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
        tile.Fill(Colors.White);
        tile.SetPixel(0, 0, Colors.Black);
        Color[,] palette = { { Colors.Black, Colors.Red, Colors.Green, Colors.Blue } };
        using Image target = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
        target.Fill(Colors.Transparent);
        OracleTileRenderer.DrawTileToImage(target, tile, 0, 0x60, palette, -4, -4);
        for (int y = 0; y < 4; y++)
        for (int x = 0; x < 4; x++)
            FailIf(target.GetPixel(x, y) != (x == 3 && y == 3 ? Colors.Blue : Colors.Black),
                "Flipped tile lost its source corner or left/top clipping.");
        target.Fill(Colors.Transparent);
        OracleTileRenderer.DrawTileToImage(target, tile, 0, 0, palette, 2, 2);
        for (int y = 0; y < 4; y++)
        for (int x = 0; x < 4; x++)
            FailIf(target.GetPixel(x, y) != (x < 2 || y < 2 ? Colors.Transparent
                    : x == 2 && y == 2 ? Colors.Blue : Colors.Black),
                "Tile drawing lost its palette or right/bottom clipping.");

        void Check()
        {
            foreach (bool sprite in new[] { false, true })
            {
                byte[] shades = OracleTileRenderer.CapturePaletteShades(source, sprite);
                for (int red = 0; red < 256; red++)
                    FailIf(shades[red] != OracleGraphicsData.PaletteShade(source.GetPixel(red, 0), sprite),
                        $"Bulk shade conversion differs from the native pixel reader at red=${red:x2} (sprite={sprite}).");
            }
        }
    }
}
