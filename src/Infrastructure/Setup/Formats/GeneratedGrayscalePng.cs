using System;
using System.IO;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Oracles.Importer;

/// <summary>Writes opaque, 8-bit grayscale atlases without a platform image API.</summary>
public static partial class GeneratedGrayscalePng
{
    internal static byte[] Encode(string path, int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0 || pixels.LongLength != (long)width * height)
            throw new InvalidDataException($"PNG '{path}': invalid {width}x{height} grayscale buffer ({pixels.Length} bytes).");

        using var compressed = new MemoryStream();
        // stored DEFLATE blocks keep atlas bytes identical across platforms.
        using (var zlib = new ZLibStream(compressed, CompressionLevel.NoCompression, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                zlib.WriteByte(0); // PNG filter: None.
                zlib.Write(pixels.AsSpan(y * width, width));
            }
        }

        return WriteImage(width, height, compressed, null);
    }

    internal static byte[] EncodeGameBoyTiles(byte[] data, int columns, int rows, bool sprites, bool inverted)
    {
        const int side = 8, tileBytes = 16, shades = 4;
        var pixels = new byte[rows * side * (columns * 2 + 1)];
        for (int tile = 0; tile < data.Length / tileBytes; tile++)
        {
            int row = sprites ? tile / (columns * 2) * 2 + tile % 2 : tile / columns;
            int col = (sprites ? tile / 2 : tile) % columns;
            for (int y = 0; y < side; y++)
            {
                int source = tile * tileBytes + y * 2;
                int offset = (row * side + y) * (columns * 2 + 1) + 1 + col * 2;
                for (int x = 0; x < side; x++)
                {
                    int shift = side - x - 1;
                    int color = ((data[source] >> shift) & 1) | (((data[source + 1] >> shift) & 1) << 1);
                    pixels[offset + x / shades] |= (byte)(color << (2 * (shades - 1 - x % shades)));
                }
            }
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.NoCompression, leaveOpen: true))
            zlib.Write(pixels);
        byte[] palette = new byte[shades * 3];
        for (int i = 0; i < shades; i++)
            palette.AsSpan(i * 3, 3).Fill((byte)((inverted ? i : shades - 1 - i) * 85));
        return WriteImage(columns * side, rows * side, compressed, palette);
    }

    private static byte[] WriteImage(int width, int height, MemoryStream compressed, byte[]? palette)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = palette is null ? (byte)8 : (byte)2;
        header[9] = palette is null ? (byte)0 : (byte)3;
        WriteChunk(output, "IHDR", header);
        if (palette is not null) WriteChunk(output, "PLTE", palette);
        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", ReadOnlySpan<byte>.Empty);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> integer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(integer, data.Length);
        output.Write(integer);
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        uint crc = UpdateCrc(uint.MaxValue, typeBytes);
        crc = UpdateCrc(crc, data) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(integer, crc);
        output.Write(integer);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320u);
        }
        return crc;
    }
}
