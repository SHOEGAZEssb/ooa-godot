using System;
using System.IO;
namespace Oracles.Importer;

/// <summary>Decode vanilla graphics and publish the CPU-readable copies.</summary>
public static partial class ImportGraphics
{
    // decompressGraphics: raw tiles, common-byte masks, or overlapping backreferences.
    public static byte[] ExpandGraphics(byte[] rom, int address, int tiles, int mode)
    {
        const int bytesPerTile = 16;
        int length = checked(tiles * bytesPerTile);
        if (mode == 0) return rom.AsSpan(address, length).ToArray();
        byte[] output = new byte[length];
        int dest = 0;
        if (mode == 2)
        {
            while (dest < output.Length)
            {
                int mask = rom[address++] << 8 | rom[address++];
                byte common = mask == 0 ? (byte)0 : rom[address++];
                for (int bit = 15; bit >= 0; bit--)
                    output[dest++] = (mask & 1 << bit) != 0 ? common : rom[address++];
            }
            return output;
        }
        if (mode is not (1 or 3)) throw new InvalidDataException($"Unsupported graphics mode {mode}.");
        while (dest < output.Length)
        {
            int flags = rom[address++];
            for (int bit = 7; bit >= 0 && dest < output.Length; bit--)
            {
                int first = rom[address++];
                if ((flags & 1 << bit) == 0)
                {
                    output[dest++] = (byte)first;
                    continue;
                }
                int second = mode == 1 ? first : rom[address++];
                int distance = mode == 1 ? (first & 31) + 1 : first + ((second & 7) << 8) + 1;
                int count = mode == 1 ? first >> 5 : second >> 3;
                if (count == 0)
                {
                    count = rom[address++];
                    if (count == 0) count = 256;
                }
                else if (mode == 1) count++;
                else count += 2;
                if (count > output.Length - dest) throw new InvalidDataException("Graphics decompression length mismatch.");
                while (count-- > 0)
                {
                    output[dest] = dest < distance ? (byte)0 : output[dest - distance];
                    dest++;
                }
            }
        }
        return output;
    }

    internal static byte[] EncodeTileset(string path, byte[] tiles)
    {
        const int tileCount = 256, bytesPerTile = 16;
        if (tiles.Length != tileCount * bytesPerTile)
            throw new InvalidDataException($"Invalid tileset VRAM length {tiles.Length} for {path}.");
        return EncodeAtlas(path, tiles, false);
    }

    internal static byte[] EncodeAtlas(string path, byte[] tiles, bool sprites)
    {
        const int bytesPerTile = 16, width = 128;
        int tileCount = tiles.Length / bytesPerTile, height = tileCount / 16 * 8;
        byte[] pixels = new byte[width * height];
        for (int tile = 0; tile < tileCount; tile++)
        for (int y = 0; y < 8; y++)
        {
            int row = tile * bytesPerTile + y * 2;
            int column = sprites ? tile / 2 % 16 : tile % 16;
            int line = sprites ? tile / 32 * 2 + tile % 2 : tile / 16;
            int dest = (line * 8 + y) * width + column * 8;
            for (int x = 0; x < 8; x++)
            {
                int bit = 7 - x;
                int shade = (tiles[row] >> bit & 1) | ((tiles[row + 1] >> bit & 1) << 1);
                pixels[dest + x] = (byte)((sprites ? shade : 3 - shade) * 85);
            }
        }
        return GeneratedGrayscalePng.Encode(path, width, height, pixels);
    }
}
