using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Native room-loader edits to the displayed tiles and collision buffer, separate from metatile IDs.</summary>
public sealed class RoomVramPatch
{
    private readonly Region[] _regions;
    private readonly (byte Cell, byte Collision)[] _collisions;

    private RoomVramPatch(byte clearFlag, bool roomFlag, Region[] regions, (byte, byte)[] collisions)
        => (InactiveAfterStoryFlag, _roomFlag, _regions, _collisions) = (clearFlag, roomFlag, regions, collisions);

    private readonly bool _roomFlag;
    public byte InactiveAfterStoryFlag { get; }

    public bool IsActive(byte roomFlags, Func<byte, bool> storyFlags) =>
        _roomFlag ? (roomFlags & InactiveAfterStoryFlag) == 0 : !storyFlags(InactiveAfterStoryFlag);

    public static RoomVramPatch Read(Stream source, Game game, LayoutAddress room, byte variant)
    {
        using (source)
        using (var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORVP"u8))
                throw new InvalidDataException("Invalid conditional room VRAM patch.");
            var version = header.ReadByte();
            if (version is not (1 or 2 or 3) || header.ReadByte() != (byte)game || header.ReadByte() != room.Group ||
                header.ReadByte() != room.Index || header.ReadByte() != variant)
                throw new InvalidDataException("Invalid conditional room VRAM patch.");
            var flag = header.ReadByte();
            var roomFlag = version >= 2 && header.ReadBoolean();
            var rectangles = new (byte X, byte Y, byte Width, byte Height)[header.ReadByte()];
            var collisions = new (byte Cell, byte Collision)[header.ReadByte()];
            for (var i = 0; i < rectangles.Length; i++)
            {
                var rect = (X: header.ReadByte(), Y: header.ReadByte(), Width: header.ReadByte(), Height: header.ReadByte());
                if (rect.Width == 0 || rect.Height == 0 || rect.X + rect.Width > 160 || rect.Y + rect.Height > 128)
                    throw new InvalidDataException("Invalid room VRAM rectangle.");
                rectangles[i] = rect;
            }
            for (var i = 0; i < collisions.Length; i++)
            {
                var cell = header.ReadByte();
                var collision = header.ReadByte();
                if (cell >= 0x80 || (cell & 15) >= 10)
                    throw new InvalidDataException("Invalid room VRAM collision coordinate.");
                collisions[i] = (cell, collision);
            }
            using var compressed = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            var regions = new Region[rectangles.Length];
            for (var i = 0; i < rectangles.Length; i++)
            {
                var (x, y, width, height) = rectangles[i];
                var packed = new byte[width * height * 2];
                compressed.ReadExactly(packed);
                var rgb = new byte[width * height * 3];
                StartupClip.DecodeRgb565(packed, rgb);
                var indices = version >= 3 ? new byte[width * height] : null;
                if (indices is not null)
                {
                    compressed.ReadExactly(indices);
                    if (indices.Any(index => index >= 32))
                        throw new InvalidDataException("Invalid conditional BG palette index.");
                }
                regions[i] = new(x, y, width, height, rgb, indices);
            }
            if (compressed.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the room VRAM patch.");
            return new(flag, roomFlag, regions, collisions);
        }
    }

    public void ApplyRgb(byte[] pixels, int width, int height, IReadOnlyDictionary<int, byte>? tileWrites = null,
        ReadOnlySpan<byte> palette = default)
    {
        if (width != 160 || height != 128 || pixels.Length != width * height * 3)
            throw new ArgumentException("Expected a complete native overworld screen.", nameof(pixels));
        foreach (var region in _regions)
            for (var y = 0; y < region.Height; y++)
            {
                var cellRow = ((region.Y + y) >> 4) * 16;
                for (var x = 0; x < region.Width;)
                {
                    var screenX = region.X + x;
                    var count = Math.Min(region.Width - x, 16 - (screenX & 15));
                    // Native setTile republishes the entire metatile in VRAM,
                    // replacing any loader-only overlay on that cell.
                    if (tileWrites?.ContainsKey(cellRow + (screenX >> 4)) != true)
                    {
                        var source = y * region.Width + x;
                        var target = pixels.AsSpan(((region.Y + y) * width + screenX) * 3, count * 3);
                        if (!palette.IsEmpty && region.Indices is { } indices)
                            for (var i = 0; i < count; i++)
                                CgbTileRaster.WriteRgb(palette, indices[source + i], target.Slice(i * 3, 3));
                        else
                            region.Pixels.AsSpan(source * 3, count * 3).CopyTo(target);
                    }
                    x += count;
                }
            }
    }

    public RoomCollision ApplyCollision(RoomCollision collision)
    {
        var cells = collision.Tiles.ToArray();
        foreach (var (cell, blocking) in _collisions)
            cells[cell] = blocking;
        return RoomCollision.FromTiles(cells);
    }

    private sealed record Region(byte X, byte Y, byte Width, byte Height, byte[] Pixels, byte[]? Indices);
}
