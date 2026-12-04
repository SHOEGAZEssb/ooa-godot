using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Native 160×16 status-bar tiles and equipped-item artwork, shared by both games.</summary>
public sealed class StatusBarArt
{
    private const int Width = 160;
    private const int Height = 16;
    private const int Tile = 8;
    private const int TileBytes = Tile * Tile * 2;
    private const int ScreenBytes = Width * Height * 2;
    private readonly byte[][] _base;
    private readonly byte[] _blank, _digits, _hearts;
    private readonly Dictionary<(int Layout, int Button, InventoryItem Item, int Level, int Seed), Patch> _items;

    private sealed record Patch(int X, int Y, int Width, int Height, byte[] Pixels, byte[]? StockGlyphs);

    private StatusBarArt(byte[][] backgrounds, byte[] blank, byte[] digits, byte[] hearts,
        Dictionary<(int Layout, int Button, InventoryItem Item, int Level, int Seed), Patch> items)
        => (_base, _blank, _digits, _hearts, _items) = (backgrounds, blank, digits, hearts, items);

    public static StatusBarArt Read(Stream source, Game game)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(5).AsSpan().SequenceEqual("ORHB\x02"u8) || header.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid native status bar.");
        var count = header.ReadUInt16();
        if (count is 0 or > 2048)
            throw new InvalidDataException("Invalid number of native status bar patches.");
        using var unpacked = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        using var input = new BinaryReader(unpacked);
        var backgrounds = new[] { Bytes(ScreenBytes), Bytes(ScreenBytes) };
        var blank = Bytes(TileBytes);
        var digits = Bytes(TileBytes * 10);
        var hearts = Bytes(TileBytes * 5);
        var items = new Dictionary<(int, int, InventoryItem, int, int), Patch>();
        for (var index = 0; index < count; index++)
        {
            var layout = input.ReadByte();
            var button = input.ReadByte();
            var item = (InventoryItem)input.ReadByte();
            var level = input.ReadByte();
            var seed = input.ReadByte();
            var x = input.ReadByte();
            var y = input.ReadByte();
            var width = input.ReadByte();
            var height = input.ReadByte();
            if (layout > 1 || button > 1 || !ItemInventory.Supports(item) || width == 0 || height == 0 ||
                x + width > Width || y + height > Height || seed > 4)
                throw new InvalidDataException("Invalid native equipped-item artwork.");
            var pixels = Bytes(width * height * 2);
            var stock = item is InventoryItem.Bomb or InventoryItem.SeedSatchel or InventoryItem.SeedShooter or InventoryItem.Slingshot
                ? Bytes(20 * TileBytes) : null;
            if (!items.TryAdd((layout, button, item, level, seed), new(x, y, width, height, pixels, stock)))
                throw new InvalidDataException("Duplicate native equipped-item artwork.");
        }
        if (unpacked.ReadByte() >= 0)
            throw new InvalidDataException("Unexpected status-bar bytes.");
        return new(backgrounds, blank, digits, hearts, items);

        byte[] Bytes(int length)
        {
            var bytes = input.ReadBytes(length);
            return bytes.Length == length ? bytes : throw new InvalidDataException("Truncated status-bar artwork.");
        }
    }

    /// <summary>Compose the native tiles as renderer-independent RGB565 pixels.</summary>
    public void Draw(Span<byte> pixels, StatusBarState state)
    {
        if (pixels.Length != ScreenBytes)
            throw new ArgumentException("Expected a complete status strip.", nameof(pixels));
        var compact = state.Capacity >= 57 ? 1 : 0;
        var columns = 7 + compact;
        var money = Math.Clamp(state.Rupees, 0, 999);
        _base[compact].CopyTo(pixels);

        for (var row = 0; row < 2; row++)
        for (var column = 0; column < columns; column++)
        {
            var heart = row * columns + column;
            var fill = Math.Clamp(state.Health - heart * 4, 0, 4);
            var art = heart < state.Capacity / 4 ? _hearts.AsSpan(fill * TileBytes, TileBytes) : _blank;
            Copy(pixels, art, (13 - compact + column) * Tile, row * Tile, Tile, Tile);
        }
        for (var digit = 2; digit >= 0; digit--)
        {
            Copy(pixels, _digits.AsSpan(money % 10 * TileBytes, TileBytes),
                (10 - compact + digit) * Tile, Tile, Tile, Tile);
            money /= 10;
        }

        DrawItem(pixels, compact, 0, state.B, state.LevelB, state.SeedB, state.StockB);
        DrawItem(pixels, compact, 1, state.A, state.LevelA, state.SeedA, state.StockA);
    }

    private void DrawItem(Span<byte> pixels, int compact, int button, InventoryItem item, int level, int seed, int stock)
    {
        if (!_items.TryGetValue((compact, button, item, level, seed), out var patch) &&
            !_items.TryGetValue((compact, button, item, 1, seed), out patch))
            return;
        Copy(pixels, patch.Pixels, patch.X, patch.Y, patch.Width, patch.Height);
        if (patch.StockGlyphs is not { } glyphs)
            return;
        stock = Math.Clamp(stock, 0, 99);
        var at = button == 0 ? 16 : 56 - compact * Tile;
        DrawDigit(stock / 10, 0, pixels);
        DrawDigit(stock % 10, 1, pixels);

        void DrawDigit(int digit, int side, Span<byte> destination)
        {
            for (var row = 0; row < Tile; row++)
            {
                var source = digit * 2 * TileBytes + (row * 2 + side) * Tile * 2;
                glyphs.AsSpan(source, Tile * 2).CopyTo(destination.Slice(((row + Tile) * Width + at + side * Tile) * 2, Tile * 2));
            }
        }
    }

    private static void Copy(Span<byte> destination, ReadOnlySpan<byte> source, int x, int y, int width, int height)
    {
        for (var row = 0; row < height; row++)
            source.Slice(row * width * 2, width * 2).CopyTo(destination.Slice(((y + row) * Width + x) * 2, width * 2));
    }
}

public readonly record struct StatusBarState(int Health, int Capacity, int Rupees,
    InventoryItem B, int LevelB, InventoryItem A, int LevelA, int SeedB = 0, int StockB = 0, int SeedA = 0, int StockA = 0);
