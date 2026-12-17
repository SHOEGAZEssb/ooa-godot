using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Oracles.Importer;

/// <summary>Checks native extraction against every reference file before building an installation contract.</summary>
internal static class OfflineCompiler
{
    internal static void Build(string root, string agesPath, string seasonsPath, string destination,
        string source, string agesSymbols, string seasonsSymbols)
    {
        byte[] ages = File.ReadAllBytes(agesPath), seasons = File.ReadAllBytes(seasonsPath);
        byte[] rom = OfflineImport.Dictionary(ages, seasons);
        var index = NativeIndexCompiler.Build(root, source, agesSymbols, seasonsSymbols, rom);
        var direct = NativeRomAssets.Extract(rom, index, CancellationToken.None);
        var reference = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        OfflineImport.AddManifests(direct);
        using var contract = new MemoryStream();
        using var header = new BinaryWriter(contract, Encoding.UTF8, leaveOpen: true);
        foreach (string game in new[] { "ages", "common", "seasons" })
        {
            string directory = Path.Combine(root, game);
            if (!File.Exists(Path.Combine(directory, "generated_tables.manifest.tsv")))
                throw new InvalidDataException($"Missing {game} manifest.");
            foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')).Order(StringComparer.Ordinal))
            {
                if (path.EndsWith(".import", StringComparison.Ordinal)) continue;
                byte[] original = File.ReadAllBytes(Path.Combine(root, path));
                if (!direct.Remove(path, out byte[]? extracted))
                    throw new InvalidDataException($"Release blocked: no native ROM reader for {path}.");
                if (!extracted.AsSpan().SequenceEqual(original) &&
                    !((path.EndsWith(".png") || path.EndsWith(".png.bin")) && SameIndexedImage(original, extracted)))
                    throw new InvalidDataException($"Native ROM mismatch at {path}, offset ${extracted.AsSpan().CommonPrefixLength(original):x}.");
                reference.Add(path, extracted);
            }
        }
        if (direct.Count != 0) throw new InvalidDataException($"Unexpected native ROM output: {direct.Keys.First()}.");
        Console.WriteLine($"Native ROM readers verified all {reference.Count} reference files.");
        byte[] archive = OfflineImport.Pack(reference, CancellationToken.None);
        header.Write(OfflineImport.Signature);
        header.Write(archive.Length);
        header.Write(SHA256.HashData(archive));
        index.Write(header);
        byte[] bytes = contract.ToArray();
        if (!new OfflineImport(bytes).Decode(ages, seasons, CancellationToken.None).AsSpan().SequenceEqual(archive))
            throw new InvalidDataException("Offline import differs from the reference ZIP.");
        Publish(destination, bytes);
        Console.WriteLine($"Verified offline import ({bytes.Length} binding bytes, {archive.Length} ZIP bytes).");
    }

    private static void Publish(string destination, byte[] bytes)
    {
        string pending = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(pending, bytes);
            File.Move(pending, destination, overwrite: true);
        }
        finally { File.Delete(pending); }
    }

    // original indexed PNGs have one unfiltered IDAT. Compare the entire header, palette and inflated rows.
    private static bool SameIndexedImage(byte[] original, byte[] extracted)
    {
        const int headerAndPalette = 57, chunkHeader = 8;
        if (original[25] != 3 || !original.AsSpan(0, headerAndPalette).SequenceEqual(extracted.AsSpan(0, headerAndPalette)))
            return false;
        return Inflate(original).AsSpan().SequenceEqual(Inflate(extracted));

        static byte[] Inflate(byte[] png)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(headerAndPalette));
            using var compressed = new MemoryStream(png, headerAndPalette + chunkHeader, length);
            using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
            using var result = new MemoryStream();
            zlib.CopyTo(result);
            return result.ToArray();
        }
    }
}
