using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>A static CGB background captured after the native room loader.</summary>
public sealed class RoomBackground
{
    // One playable view, independent of the full room's dimensions.
    public const int Width = 160;
    public const int Height = 128;

    private const int BankSize = 4096;
    private const int LegacyHeaderSize = 12;
    private readonly byte[] _bytes;

    private RoomBackground(byte[] bytes, int columns, int rows)
        => (_bytes, PixelWidth, PixelHeight) = (bytes, columns * 8, rows * 8);

    public int PixelWidth { get; }
    public int PixelHeight { get; }

    /// <summary>Read a versioned capture and reject one from a different entrance state.</summary>
    public static RoomBackground Read(Stream source, Game game, RoomEntry entry)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            var header = reader.ReadBytes(LegacyHeaderSize);
            if (header.Length != LegacyHeaderSize || !header.AsSpan(0, 4).SequenceEqual("ORBG"u8) ||
                header[4] is not (1 or 2))
                throw new InvalidDataException("Invalid room background format.");

            if (header[5] != (byte)game || header[6] != entry.Layout.Group || header[7] != entry.Layout.Index ||
                header[8] != entry.Variant || header[9] != entry.Tileset.Mapping ||
                header[10] != entry.Tileset.Graphics || header[11] != entry.Tileset.Palette)
                throw new InvalidDataException($"Room background does not match {game} {entry.Layout}, variant {entry.Variant}.");

            var columns = header[4] == 1 ? Width / 8 : reader.ReadByte();
            var rows = header[4] == 1 ? Height / 8 : reader.ReadByte();
            var large = entry.Layout.Group >= (game == Game.Ages ? 4 : 5);
            if ((columns, rows) != (large ? (30, 22) : (20, 16)))
                throw new InvalidDataException("Background dimensions do not match the room type.");

            var count = 2 * columns * rows + 2 * BankSize + 64;
            var bytes = reader.ReadBytes(count);
            if (bytes.Length != count || source.ReadByte() != -1)
                throw new InvalidDataException("Invalid room background size.");
            return new RoomBackground(bytes, columns, rows);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated room background.", error);
        }
    }

    /// <summary>Render the CGB background, without sprites, scroll, animation or color correction.</summary>
    public byte[] RenderRgb()
    {
        var pixels = new byte[PixelWidth * PixelHeight * 3];
        var columns = PixelWidth / 8;
        var rows = PixelHeight / 8;
        var tileCount = columns * rows;
        var graphics = tileCount * 2;
        var palettes = graphics + BankSize * 2;

        for (var tileY = 0; tileY < rows; tileY++)
        for (var tileX = 0; tileX < columns; tileX++)
        {
            var mapIndex = tileY * columns + tileX;
            var tileIndex = _bytes[mapIndex];
            var attributes = _bytes[mapIndex + tileCount];
            var palette = palettes + (attributes & 7) * 8;
            var bank = (attributes & 8) == 0 ? 0 : BankSize;
            // In signed mode $80 addresses $8800 and $00 addresses $9000.
            var tile = graphics + bank + (tileIndex ^ 0x80) * 16;
            var flipX = (attributes & 0x20) != 0;
            var flipY = (attributes & 0x40) != 0;

            for (var y = 0; y < 8; y++)
            {
                var plane = tile + (flipY ? 7 - y : y) * 2;
                var pixel = ((tileY * 8 + y) * PixelWidth + tileX * 8) * 3;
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
