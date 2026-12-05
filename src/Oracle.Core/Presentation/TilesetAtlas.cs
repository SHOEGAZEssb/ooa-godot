namespace Oracle.Core;

/// <summary>Reusable metatile artwork independently loaded from a native CGB tileset.</summary>
public sealed class TilesetAtlas
{
    private const int MapBytes = 256 * 8;
    private const int PatternBytes = CgbTileRaster.BankSize * 2;
    private const int PaletteBytes = 64;
    private readonly byte[] _bytes;

    private TilesetAtlas(byte[] bytes) => _bytes = bytes;

    /// <summary>Identify the base artwork without including a logical or physical room.</summary>
    public static string Key(TilesetFields fields) => Convert.ToHexString(Signature(fields)).ToLowerInvariant();

    /// <summary>Separate side-view graphics which the original loader recolors or reloads per dungeon context.</summary>
    public static string SideViewKey(TilesetFields fields) => $"{Key(fields)}-side-{fields.DungeonAndCollision:x2}";

    private static byte[] Signature(TilesetFields fields)
        => [fields.Flags, fields.UniqueGraphics, fields.Graphics, fields.Palette, fields.Mapping, fields.Animation];

    public static TilesetAtlas Read(Stream source, Game game, TilesetFields fields)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORTA"u8) || reader.ReadByte() != 1 ||
            reader.ReadByte() != (byte)game || !reader.ReadBytes(6).AsSpan().SequenceEqual(Signature(fields)))
            throw new InvalidDataException("This atlas does not match the selected tileset.");
        var payloadLength = MapBytes + PatternBytes + PaletteBytes;
        var bytes = reader.ReadBytes(payloadLength);
        if (bytes.Length != payloadLength || source.ReadByte() != -1)
            throw new InvalidDataException("Incorrect tileset atlas length.");
        return new(bytes);
    }

    /// <summary>Compose one imported layout with optional native room-tile substitutions.</summary>
    public byte[] RenderRgb(RoomLayout layout, IReadOnlyDictionary<int, byte>? replacements = null,
        ReadOnlySpan<byte> palette = default, RoomTileAnimation.Frame? animation = null)
    {
        if (!palette.IsEmpty && palette.Length != PaletteBytes)
            throw new ArgumentException("Expected eight CGB background palettes.", nameof(palette));
        var patterns = _bytes.AsSpan(MapBytes, PatternBytes);
        if (animation is not null)
        {
            var animated = patterns.ToArray();
            animation.Overlay(animated);
            patterns = animated;
        }
        var width = layout.Width * 16;
        var pixels = new byte[width * layout.Height * 16 * 3];
        for (var y = 0; y < layout.Height; y++)
        for (var x = 0; x < layout.Width; x++)
        {
            var id = replacements?.GetValueOrDefault(y * 16 + x, layout.TileAt(x, y)) ?? layout.TileAt(x, y);
            DrawMetatile(id, pixels, width, x * 16, y * 16, patterns, palette);
        }
        return pixels;
    }

    /// <summary>Render a standalone metatile using the same atlas and palette as its room.</summary>
    public byte[] RenderMetatileRgb(byte id)
    {
        var pixels = new byte[16 * 16 * 3];
        DrawMetatile(id, pixels, 16, 0, 0, _bytes.AsSpan(MapBytes, PatternBytes));
        return pixels;
    }

    /// <summary>Apply this room's palette to an indexed native background region.</summary>
    public byte[] RenderPaletteIndices(ReadOnlySpan<byte> indices)
    {
        if (indices.ContainsAnyExceptInRange((byte)0, (byte)31))
            throw new ArgumentException("Expected 5-bit CGB palette indices.", nameof(indices));
        var palettes = _bytes.AsSpan(MapBytes + PatternBytes, PaletteBytes);
        var pixels = new byte[indices.Length * 3];
        for (var index = 0; index < indices.Length; index++)
            CgbTileRaster.WriteRgb(palettes, indices[index], pixels.AsSpan(index * 3, 3));
        return pixels;
    }

    private void DrawMetatile(byte id, byte[] pixels, int width, int x, int y, ReadOnlySpan<byte> patterns,
        ReadOnlySpan<byte> palette = default)
    {
        var palettes = palette.IsEmpty ? _bytes.AsSpan(MapBytes + PatternBytes, PaletteBytes) : palette;
        var map = id * 8;
        for (var quadrant = 0; quadrant < 4; quadrant++)
            CgbTileRaster.Draw(patterns, palettes, _bytes[map + quadrant], _bytes[map + 4 + quadrant], pixels, width,
                x + (quadrant & 1) * 8, y + (quadrant >> 1) * 8);
    }
}
