using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>A static 160×128 background captured after the native room loader.</summary>
public sealed class RoomBackground
{
    public const int Width = 160;
    public const int Height = 128;

    private const int Columns = Width / 8;
    private const int Rows = Height / 8;
    private const int TileCount = Columns * Rows;
    private const int BankSize = 4096;
    private const int HeaderSize = 12;
    private const int ByteCount = HeaderSize + 2 * TileCount + 2 * BankSize + 64;

    private readonly byte[] _bytes;

    private RoomBackground(byte[] bytes) => _bytes = bytes;

    /// <summary>Read a versioned capture and reject one from a different entrance state.</summary>
    public static RoomBackground Read(Stream source, Game game, RoomEntry entry)
    {
        var bytes = new byte[ByteCount];
        try
        {
            source.ReadExactly(bytes);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated room background.", error);
        }

        if (source.ReadByte() != -1 || !bytes.AsSpan(0, 4).SequenceEqual("ORBG"u8) || bytes[4] != 1)
            throw new InvalidDataException("Invalid room background format or size.");

        if (bytes[5] != (byte)game || bytes[6] != entry.Layout.Group || bytes[7] != entry.Layout.Index ||
            bytes[8] != entry.Variant || bytes[9] != entry.Tileset.Mapping ||
            bytes[10] != entry.Tileset.Graphics || bytes[11] != entry.Tileset.Palette)
            throw new InvalidDataException($"Room background does not match {game} {entry.Layout}, variant {entry.Variant}.");

        return new RoomBackground(bytes);
    }

    /// <summary>Render the CGB background, without sprites, scroll, animation or color correction.</summary>
    public byte[] RenderRgb()
    {
        var pixels = new byte[Width * Height * 3];
        var graphics = HeaderSize + TileCount * 2;
        var palettes = graphics + BankSize * 2;

        for (var tileY = 0; tileY < Rows; tileY++)
        for (var tileX = 0; tileX < Columns; tileX++)
        {
            var mapIndex = HeaderSize + tileY * Columns + tileX;
            var tileIndex = _bytes[mapIndex];
            var attributes = _bytes[mapIndex + TileCount];
            var palette = palettes + (attributes & 7) * 8;
            var bank = (attributes & 8) == 0 ? 0 : BankSize;
            // In signed mode $80 addresses $8800 and $00 addresses $9000.
            var tile = graphics + bank + (tileIndex ^ 0x80) * 16;
            var flipX = (attributes & 0x20) != 0;
            var flipY = (attributes & 0x40) != 0;

            for (var y = 0; y < 8; y++)
            {
                var plane = tile + (flipY ? 7 - y : y) * 2;
                var pixel = ((tileY * 8 + y) * Width + tileX * 8) * 3;
                for (var x = 0; x < 8; x++)
                {
                    var bit = flipX ? x : 7 - x;
                    var color = ((_bytes[plane] >> bit) & 1) | (((_bytes[plane + 1] >> bit) & 1) << 1);
                    var rgb555 = BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(palette + color * 2, 2));
                    pixels[pixel++] = (byte)((rgb555 & 31) << 3);
                    pixels[pixel++] = (byte)(((rgb555 >> 5) & 31) << 3);
                    pixels[pixel++] = (byte)(((rgb555 >> 10) & 31) << 3);
                }
            }
        }

        return pixels;
    }
}
