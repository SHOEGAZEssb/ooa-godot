using Oracles.Importer;

namespace Oracles.Importer.Tests;

internal static class ImportCacheTests
{
    public static void Run(string root)
    {
        string project = Path.Combine(root, "cache ' [0]");
        string tools = Path.Combine(project, "tools");
        string sources = Path.Combine(project, "disassembly");
        string output = Path.Combine(project, "output");
        Directory.CreateDirectory(Path.Combine(tools, "OracleImporter/Definitions"));
        Directory.CreateDirectory(sources);
        Directory.CreateDirectory(output);
        string linked = Path.Combine(project, "src/Features/Scripting/CutsceneFieldShape.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(linked)!);
        File.WriteAllText(linked, "schema");
        string importerProject = Path.Combine(tools, "OracleImporter/OracleImporter.csproj");
        File.WriteAllText(importerProject,
            "<Project><ItemGroup><Compile Include=\"../../src/Features/Scripting/CutsceneFieldShape.cs\" Link=\"schema.cs\" /></ItemGroup></Project>");
        string source = Path.Combine(sources, "fixture.s");
        File.WriteAllText(source, "root:\n.db $01\n");
        string rom = Path.Combine(project, "fixture.gbc");
        File.WriteAllBytes(rom, new byte[] { 1, 2, 3 });
        string asset = Path.Combine(output, "fixture.bin");
        File.WriteAllBytes(asset, new byte[] { 4, 5, 6 });
        string seasons = Path.Combine(project, "seasons.gbc");
        string symbols = Path.Combine(project, "seasons.sym");
        string agesSymbols = Path.Combine(project, "ages.sym");
        string selectors = Path.Combine(tools, "OracleImporter/Definitions/dialogue.tsv");
        string contract = Path.Combine(project, "offline.contract");
        string[] cartridgeFiles = [rom, seasons, agesSymbols, symbols];
        foreach (string path in new[] { seasons, symbols, agesSymbols, selectors, contract })
            File.WriteAllText(path, "fixture");
        ImportCache Open() => new(tools, sources, output, cartridgeFiles, contract);
        void Publish() { using ImportCache cache = Open(); cache.Complete(); }
        bool Reuse() { using ImportCache cache = Open(); return cache.TryReuse(false); }

        Assert(!Reuse(), "fresh output was incorrectly reused");
        Publish();
        Assert(Reuse(), "unchanged input/output could not be reused");
        using (ImportCache cache = Open()) Assert(!cache.TryReuse(true), "forced import reused cached outputs");
        File.WriteAllText(Path.Combine(output, "fixture.png.import"), "Godot metadata");
        Assert(Reuse(), "Godot metadata invalidated generated assets");
        var compiler = new OfflineCompiler(tools, sources, rom, seasons, agesSymbols, symbols, output);
        byte[] original = File.ReadAllBytes(asset);
        string suffix;
        using (ImportCache cache = Open())
        {
            suffix = cache.BeginPublication();
            File.WriteAllBytes(asset + suffix, original[..2]);
            // simulate termination before rename and cache completion.
        }
        Assert(!Reuse(), "interrupted publication bypassed recovery");
        var expected = new Dictionary<string, byte[]> { ["fixture.bin"] = [9] };
        foreach (var (unexpected, content) in new (string, byte[])[]
        {
            (asset + ".tmp", [4]),
            (asset + ".other" + suffix, [4]),
            ($"{asset}.{Guid.NewGuid():N}.tmp", [9]),
        })
        {
            File.WriteAllBytes(unexpected, content);
            using ImportCache cache = Open();
            bool rejected = false;
            try { compiler.PublishAssets(expected, 1, cache.BeginPublication()); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected && File.ReadAllBytes(unexpected).SequenceEqual(content) && File.Exists(asset + suffix) &&
                File.ReadAllBytes(asset).SequenceEqual(original),
                "recovery modified a directory containing unknown files");
            File.Delete(unexpected);
        }
        using (ImportCache cache = Open())
        {
            Assert(!cache.TryReuse(true), "forced retry reused interrupted output");
            compiler.PublishAssets(expected, 1, cache.BeginPublication());
            cache.Complete();
        }
        Assert(!File.Exists(asset + suffix) && File.ReadAllBytes(asset).SequenceEqual(expected["fixture.bin"]) &&
            File.ReadAllText(Path.Combine(output, "fixture.png.import")) == "Godot metadata" && Reuse(),
            "interrupted write blocked changed output or damaged unrelated metadata");
        string invalidText = Path.Combine(output, "broken.tsv");
        File.WriteAllBytes(invalidText, [0xff]);
        Assert(!Reuse(), "invalid UTF-8 output was reused");
        File.Delete(invalidText);
        DateTime timestamp = File.GetLastWriteTimeUtc(source);
        File.WriteAllText(source, "root:\n.db $02\n");
        File.SetLastWriteTimeUtc(source, timestamp);
        Assert(!Reuse(), "same-size, same-timestamp source edit was missed");
        Publish();
        timestamp = File.GetLastWriteTimeUtc(asset);
        File.WriteAllBytes(asset, [7]);
        File.SetLastWriteTimeUtc(asset, timestamp);
        Assert(!Reuse(), "same-size, same-timestamp output corruption was missed");
        Publish();
        File.WriteAllText(Path.Combine(sources, "sprite.properties"), "invert: true");
        Assert(!Reuse(), "new non-assembly input was missed");
        Publish();
        File.Delete(asset);
        Assert(!Reuse(), "missing generated output was reused");
        File.WriteAllBytes(asset, new byte[] { 4, 5, 6 });
        Publish();
        File.WriteAllBytes(Path.Combine(output, "extra.bin"), new byte[] { 0 });
        Assert(!Reuse(), "unexpected output was missed");
        File.Delete(Path.Combine(output, "extra.bin"));
        foreach (string path in new[] { seasons, symbols, agesSymbols, selectors, contract })
        {
            File.WriteAllText(path, "changed");
            Assert(!Reuse(), $"Cache missed a changed {Path.GetFileName(path)}.");
            File.WriteAllText(path, "fixture");
            Assert(Reuse(), $"Restoring {Path.GetFileName(path)} failed.");
        }
        File.Delete(contract);
        Assert(!Reuse(), "A missing contract was reused.");
        File.WriteAllText(contract, "fixture");
        File.WriteAllText(linked, "changed schema");
        Assert(!Reuse(), "linked schema source edit was missed");
        Publish();
        string native = Path.Combine(project, "src/native.cs");
        File.WriteAllText(native, "native projection");
        File.WriteAllText(importerProject,
            "<Project><ItemGroup><Compile Include=\"../../src/Features/Scripting/CutsceneFieldShape.cs\" Link=\"schema.cs\" /><Compile Include=\"../../src/native.cs\" Link=\"native.cs\" /></ItemGroup></Project>");
        Publish();
        File.WriteAllText(native, "changed native projection");
        Assert(!Reuse(), "new linked native source was omitted from the recipe fingerprint");
        Publish();
        using (ImportCache cache = Open())
        {
            File.WriteAllText(source, "changed during import");
            bool rejected = false;
            try { cache.Complete(); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "inputs changed during generation but cache was published");
        }
        Assert(!Reuse(), "failed import published a valid cache");
        Publish();
        using (ImportCache cache = Open())
        {
            bool locked = false;
            try { using ImportCache conflicting = Open(); }
            catch (IOException) { locked = true; }
            Assert(locked, "two importers could own the same output");
            locked = false;
            try { using var conflicting = new ImportCache(tools, sources, output + Path.DirectorySeparatorChar, cartridgeFiles, contract); }
            catch (IOException) { locked = true; }
            Assert(locked, "trailing separator bypassed the output lock");
        }
        string state = Directory.GetFiles(Path.Combine(project, ".cache/oracle-import"), "*.json").Single();
        File.WriteAllText(state, "broken json");
        Assert(!Reuse(), "corrupt cache did not request regeneration");
        bool rootRejected = false;
        try { using var cache = new ImportCache(tools, sources, Path.GetPathRoot(output)!, cartridgeFiles, contract); }
        catch (InvalidDataException) { rootRejected = true; }
        Assert(rootRejected, "filesystem-root output could contain the cache metadata itself");
        Console.WriteLine("Import-cache fixtures passed (content hashes, outputs, metadata, force, schema, failure and locking).");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
