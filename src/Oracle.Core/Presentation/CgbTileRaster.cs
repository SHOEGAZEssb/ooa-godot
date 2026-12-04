using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Decode one signed-address CGB background tile into a shared RGB surface.</summary>
internal static class CgbTileRaster
{
    internal const int BankSize = 4096;

    internal static void Draw(ReadOnlySpan<byte> patterns, ReadOnlySpan<byte> palettes, byte tileIndex, byte attributes,
        Span<byte> pixels, int width, int left, int top)
    {
        var bank = (attributes & 8) == 0 ? 0 : BankSize;
        var tile = bank + (tileIndex ^ 0x80) * 16;
        var palette = (attributes & 7) * 8;
        var flipX = (attributes & 0x20) != 0;
        var flipY = (attributes & 0x40) != 0;
        for (var y = 0; y < 8; y++)
        {
            var plane = tile + (flipY ? 7 - y : y) * 2;
            var pixel = ((top + y) * width + left) * 3;
            for (var x = 0; x < 8; x++)
            {
                var bit = flipX ? x : 7 - x;
                var color = ((patterns[plane] >> bit) & 1) | (((patterns[plane + 1] >> bit) & 1) << 1);
                WriteRgb(palettes, (palette >> 1) + color, pixels.Slice(pixel, 3));
                pixel += 3;
            }
        }
    }
    internal static void WriteRgb(ReadOnlySpan<byte> palettes, int color, Span<byte> pixel)
    {
        var rgb555 = BinaryPrimitives.ReadUInt16LittleEndian(palettes.Slice(color * 2, 2));
        pixel[0] = (byte)((rgb555 & 31) << 3);
        pixel[1] = (byte)(((rgb555 >> 5) & 31) << 3);
        pixel[2] = (byte)(((rgb555 >> 10) & 31) << 3);
    }
}
