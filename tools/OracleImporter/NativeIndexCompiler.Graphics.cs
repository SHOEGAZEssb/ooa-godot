using System.Buffers.Binary;
using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // an export can rename the same source sheet in several different scenes.
    private static void BindGraphics(string game, string folder, string source, Hashtable symbols, List<NativeAssetIndex.Graphic> sheets)
    {
        string definition = Path.Combine(folder, "graphics.tsv");
        using var rows = File.OpenText(definition);
        if (rows.ReadLine() != "# asset-path\tdisassembly-sheet")
            throw new InvalidDataException($"Missing graphics selector header in {definition}.");

        var assets = new SortedDictionary<string, string>(StringComparer.Ordinal);
        while (rows.ReadLine() is string line)
        {
            string[] fields = line.Split('\t');
            if (fields.Length != 2 ||
                !Regex.IsMatch(fields[0], @"^[A-Za-z0-9_]+(/[A-Za-z0-9_]+)+\.(png|bin)$") ||
                !Regex.IsMatch(fields[1], $@"^gfx(_compressible)?/(common|{game})/[A-Za-z0-9_]+\.(png|bin)$") ||
                Path.GetExtension(fields[0]) != Path.GetExtension(fields[1]) ||
                !assets.TryAdd(fields[0], fields[1]))
                throw new InvalidDataException($"Invalid or duplicate graphics selector in {definition}: {line}");
        }

        foreach (var (asset, sheet) in assets)
        {
            string name = Path.GetFileNameWithoutExtension(sheet);
            if (symbols[name] is not int address || symbols.ContainsKey("ambiguous:" + name))
                throw new InvalidDataException($"Missing or ambiguous graphic symbol {game}/{name}.");
            sheets.Add(DescribeSheet($"{game}/{asset}", source, sheet, address));
        }
    }

    private static NativeAssetIndex.Graphic DescribeSheet(string path, string source, string sheet, int address)
    {
        const int tileSize = 8, bytesPerTile = 16;
        string file = Path.Combine(source, sheet);
        int columns = 0, rows = 0, mode = 0, count;
        bool inverted = false, interleaved = Path.GetFileName(sheet).StartsWith("spr_", StringComparison.Ordinal);
        if (sheet.EndsWith(".png", StringComparison.Ordinal))
        {
            // indexed source PNGs put PLTE immediately after IHDR. Only the layout
            // and grayscale direction are needed to reconstruct a sheet from ROM.
            using var png = File.OpenRead(file);
            Span<byte> header = stackalloc byte[42];
            png.ReadExactly(header);
            if (!header[12..16].SequenceEqual("IHDR"u8) || header[25] != 3 ||
                !header[37..41].SequenceEqual("PLTE"u8) || header[41] is not (0 or 255))
                throw new InvalidDataException($"Expected an indexed grayscale sheet at {sheet}.");
            int width = BinaryPrimitives.ReadInt32BigEndian(header[16..]);
            int height = BinaryPrimitives.ReadInt32BigEndian(header[20..]);
            if (width <= 0 || height <= 0 || width % tileSize != 0 || height % tileSize != 0)
                throw new InvalidDataException($"Invalid tile dimensions for {sheet}: {width}x{height}.");
            columns = width / tileSize;
            rows = height / tileSize;
            count = checked(columns * rows);
            inverted = header[41] == 0;
        }
        else
        {
            long length = new FileInfo(file).Length;
            if (length % bytesPerTile != 0)
                throw new InvalidDataException($"Unaligned map length for {sheet}.");
            count = checked((int)(length / bytesPerTile));
        }

        string properties = Path.ChangeExtension(file, ".properties");
        if (File.Exists(properties))
        {
            foreach (string setting in File.ReadLines(properties))
            {
                string[] pair = setting.Split(':', 2, StringSplitOptions.TrimEntries);
                if (pair[0] == "tile_padding") count -= int.Parse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture);
                if (pair[0] == "interleave") interleaved = bool.Parse(pair[1]);
            }
        }

        string cmp = Path.ChangeExtension(Path.Combine(source, "precompressed", sheet), ".cmp");
        if (File.Exists(cmp))
        {
            using var compressed = File.OpenRead(cmp);
            Span<byte> header = stackalloc byte[3];
            compressed.ReadExactly(header);
            mode = header[0];
            int length = BinaryPrimitives.ReadUInt16LittleEndian(header[1..]);
            if (mode > 3 || length != count * bytesPerTile)
                throw new InvalidDataException($"Compression header disagrees with sheet layout for {sheet}.");
        }
        if (count <= 0) throw new InvalidDataException($"Empty graphic selector for {sheet}.");
        return new(path, address, count, mode, columns, rows, interleaved, inverted);
    }
}
