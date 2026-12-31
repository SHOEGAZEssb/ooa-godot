using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Oracles.Importer;

/// <summary>Compiles the index from source selectors and publishes the same pack that Godot installs.</summary>
internal sealed class OfflineCompiler(string tools, string source, string agesPath, string seasonsPath,
    string agesSymbols, string seasonsSymbols, string output)
{
    // canonical offline archive for both verified US ROMs.
    // includes the three manifests, sorted paths and decoded images with deterministic compression.
    // Native animation cursor tables are additive; only the two game manifests also change.
    internal const int ReferenceCount = 15426;
    internal const string ReferenceDigest = "a71f89ec23f8546752d9b36d3aeaf8e0aea56d78647d75826295ce23211196a0";
    private sealed record Result(Dictionary<string, byte[]> Files, byte[] Contract);

    internal void Run(int workers, bool force, bool verify, bool profile)
    {
        var clock = Stopwatch.StartNew();
        var last = TimeSpan.Zero;
        void Report(string phase)
        {
            if (profile) Console.WriteLine($"{phase} took {(clock.Elapsed - last).TotalSeconds:F3}s.");
            last = clock.Elapsed;
        }
        string assets = Path.GetFullPath(Path.Combine(tools, "../assets"));
        bool project = output.Equals(Path.Combine(assets, "oracle"),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        string? path = project ? Path.Combine(assets, "offline.contract") : null;
        using var cache = new ImportCache(tools, source, output, [agesPath, seasonsPath, agesSymbols, seasonsSymbols], path);
        if (cache.TryReuse(force || verify))
        {
            Console.WriteLine($"Verified cached import of {cache.AssetCount} files in {clock.Elapsed.TotalSeconds:F3}s.");
            return;
        }
        Report("Input verification");
        byte[] ages = File.ReadAllBytes(agesPath), seasons = File.ReadAllBytes(seasonsPath);
        var result = Compile(ages, seasons, workers);
        Report("Index compilation and extraction");
        if (verify)
        {
            // each compiler starts without access to the other instance's bindings or outputs.
            var serial = Compile(ages, seasons, 1);
            if (!result.Contract.AsSpan().SequenceEqual(serial.Contract))
                throw new InvalidDataException("Independent imports produced different offline contracts.");
            CheckFiles(result.Files, serial.Files.Keys, key => serial.Files[key]);
            Console.WriteLine($"Verified {(workers == 1 ? "repeated serial" : "parallel and serial")} imports and identical bindings.");
            Report("Serial reference comparison");
        }

        string suffix = cache.BeginPublication();
        PublishAssets(result.Files, workers, suffix);
        if (path != null)
        {
            // the contract lives outside the asset tree scanned above.
            File.Delete(path + suffix);
            Publish(path, result.Contract, suffix);
            File.Delete(Path.Combine(assets, "offline.recipe"));
        }
        Report("Publication and readback");
        cache.Complete();
        Console.WriteLine($"Verified {cache.AssetCount} files in {clock.Elapsed.TotalSeconds:F3}s. Archive SHA-256 {ReferenceDigest}.");
    }

    private Result Compile(byte[] ages, byte[] seasons, int workers)
    {
        byte[] rom = OfflineImport.Dictionary(ages, seasons);
        var index = NativeIndexCompiler.Build(Path.Combine(tools, "OracleImporter/Definitions"),
            source, agesSymbols, seasonsSymbols, rom, workers);
        var files = NativeRomAssets.Extract(rom, index, CancellationToken.None);
        CutsceneStreamValidator.Validate(files);
        OfflineImport.AddManifests(files);
        byte[] archive = OfflineImport.Pack(files, CancellationToken.None);
        byte[] digest = SHA256.HashData(archive);
        RequireReference(files.Count, digest);

        using var stream = new MemoryStream();
        using var header = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        header.Write(OfflineImport.Signature);
        header.Write(archive.Length);
        header.Write(digest);
        index.Write(header);
        byte[] contract = stream.ToArray();
        byte[] installed = new OfflineImport(contract).Decode(ages, seasons, CancellationToken.None);
        if (!installed.AsSpan().SequenceEqual(archive))
            throw new InvalidDataException("The saved index did not reproduce the development archive.");
        return new(files, contract);
    }

    internal static void RequireReference(int count, byte[] digest)
    {
        string actual = Convert.ToHexStringLower(digest);
        if (count != ReferenceCount || actual != ReferenceDigest)
            throw new InvalidDataException($"Import differs from the verified reference. Expected {ReferenceCount} files " +
                $"and SHA-256 {ReferenceDigest}, got {count} files and {actual}. Review the data change before updating the reference.");
    }

    private IEnumerable<string> OutputPaths() =>
        Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .Where(file => !file.EndsWith(".import", StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetRelativePath(output, file).Replace('\\', '/'));

    internal void PublishAssets(Dictionary<string, byte[]> files, int workers, string suffix)
    {
        if (Directory.Exists(output)) PrepareOutput(files, suffix);
        var schedule = new ParallelOptions { MaxDegreeOfParallelism = workers };
        Parallel.ForEach(files, schedule, pair => Publish(Path.Combine(output, pair.Key), pair.Value, suffix));
        CheckFiles(files, OutputPaths(), key => File.ReadAllBytes(Path.Combine(output, key)));
    }

    // validate every leftover before removing any. Only the locked publication owns this suffix.
    private void PrepareOutput(IReadOnlyDictionary<string, byte[]> expected, string suffix)
    {
        var pending = new List<string>();
        foreach (string file in OutputPaths())
        {
            if (expected.ContainsKey(file)) continue;
            string path = Path.Combine(output, file);
            if (!file.EndsWith(suffix, StringComparison.Ordinal) || !expected.ContainsKey(file[..^suffix.Length]) ||
                File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException($"Unexpected output '{file}' under '{output}'. Move it out before importing.");
            pending.Add(path);
        }
        foreach (string path in pending) File.Delete(path);
    }

    private static void CheckFiles(Dictionary<string, byte[]> expected, IEnumerable<string> paths, Func<string, byte[]> read)
    {
        var pending = expected.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (string relative in paths)
        {
            if (!pending.Remove(relative)) throw new InvalidDataException($"Unexpected output '{relative}'.");
            if (!expected[relative].AsSpan().SequenceEqual(read(relative)))
                throw new InvalidDataException($"Mismatched output '{relative}'.");
        }
        if (pending.Count != 0) throw new InvalidDataException($"Missing output '{pending.First()}'.");
    }

    private static void Publish(string destination, byte[] bytes, string suffix)
    {
        if (File.Exists(destination) && File.ReadAllBytes(destination).AsSpan().SequenceEqual(bytes)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string pending = destination + suffix;
        var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) stream.Write(bytes);
            File.Move(pending, destination, overwrite: true);
        }
        finally { File.Delete(pending); }
    }
}
