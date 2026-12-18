using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace Oracles.Importer;

/// <summary>
/// Holds the destination lock from input fingerprinting through reuse or regeneration. Dispose to release
/// it.
/// </summary>
public sealed class ImportCache : IDisposable
{
    private const int Version = 2;
    private readonly string _tools;
    private readonly string _disassembly;
    private readonly string[] _cartridgeFiles;
    private readonly string _destination;
    private readonly string? _contract;
    private readonly string _statePath;
    private readonly FileStream _outputLock;
    private readonly string _inputs;

    /// <summary>Acquires exclusive ownership before hashing inputs.</summary>
    /// <exception cref="IOException">The output lock cannot be acquired.</exception>
    public ImportCache(string tools, string disassembly, string destination, string[] cartridgeFiles, string? contract)
    {
        _tools = Path.GetFullPath(tools);
        _disassembly = Path.GetFullPath(disassembly);
        _cartridgeFiles = cartridgeFiles.Select(Path.GetFullPath).ToArray();
        _destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        _contract = contract;
        string cacheRoot = Path.GetFullPath(Path.Combine(_tools, "../.cache/oracle-import"));
        string outputPrefix = Path.EndsInDirectorySeparator(_destination)
            ? _destination : _destination + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (cacheRoot.Equals(_destination, comparison) || cacheRoot.StartsWith(outputPrefix, comparison))
            throw new InvalidDataException("Import output must not contain its .cache/oracle-import metadata.");
        Directory.CreateDirectory(cacheRoot);
        string identity = OperatingSystem.IsWindows() ? _destination.ToUpperInvariant() : _destination;
        string key = Hash(Encoding.UTF8.GetBytes(identity));
        _statePath = Path.Combine(cacheRoot, key + ".json");
        try
        {
            _outputLock = new FileStream(Path.Combine(cacheRoot, key + ".lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException exception)
        {
            throw new IOException($"Another import owns output '{_destination}'.", exception);
        }
        try { _inputs = FingerprintInputs(); }
        catch { _outputLock.Dispose(); throw; }
    }

    /// <summary>Diagnostic for the most recent reuse decision.</summary>
    public string Reason { get; private set; } = "no previous complete import";
    public int AssetCount { get; private set; }

    /// <summary>Requires matching input and output hashes. Force bypasses reuse even on a match.</summary>
    public bool TryReuse(bool force)
    {
        if (force) { Reason = "forced complete import"; return false; }
        if (_outputLock.Length != 0) { Reason = "interrupted publication"; return false; }
        if (!File.Exists(_statePath) || !Directory.Exists(_destination))
            return false;
        try
        {
            ImportCacheState? state = JsonSerializer.Deserialize<ImportCacheState>(File.ReadAllBytes(_statePath));
            if (state is null || state.Version != Version || state.Inputs != _inputs ||
                state.Contract != ContractHash())
            {
                Reason = "inputs changed";
                return false;
            }
            GeneratedAssetManifest actual = GeneratedAssetManifest.Capture(_destination);
            if (actual.Entries.Count != state.AssetCount || FingerprintOutputs(actual) != state.Outputs)
            {
                Reason = "outputs changed";
                return false;
            }
            AssetCount = state.AssetCount;
            Reason = "all input and output hashes match";
            return true;
        }
        catch (Exception exception) when (exception is IOException or JsonException or DecoderFallbackException ||
            exception is AggregateException failures && failures.Flatten().InnerExceptions.All(
                error => error is IOException or DecoderFallbackException))
        {
            Reason = "cache or outputs need regeneration";
            return false;
        }
    }

    // persist one ID before any worker stages a file. A killed process releases the lock but leaves the ID.
    internal string BeginPublication()
    {
        byte[] id = Guid.NewGuid().ToByteArray();
        _outputLock.Position = 0;
        if (_outputLock.Length == id.Length)
            _outputLock.ReadExactly(id);
        else
        {
            _outputLock.SetLength(0);
            _outputLock.Write(id);
            _outputLock.Flush(flushToDisk: true);
        }
        return $".{new Guid(id):N}.tmp";
    }

    /// <summary>Publishes cache metadata only after rechecking inputs.</summary>
    /// <exception cref="InvalidDataException">Inputs changed during import or no assets were produced.</exception>
    public void Complete()
    {
        if (FingerprintInputs() != _inputs)
            throw new InvalidDataException("Import inputs changed during generation; rerun the import.");
        GeneratedAssetManifest assets = GeneratedAssetManifest.Capture(_destination);
        if (assets.Entries.Count == 0)
            throw new InvalidDataException("Cannot cache an import with no generated assets.");
        var state = new ImportCacheState(Version, _inputs, FingerprintOutputs(assets), assets.Entries.Count, ContractHash());
        string temporary = _statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state));
            File.Move(temporary, _statePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        _outputLock.SetLength(0);
        AssetCount = assets.Entries.Count;
    }

    public void Dispose() => _outputLock.Dispose();

    private string FingerprintInputs()
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(digest, "oracle-import-cache-" + Version);
        Append(digest, _disassembly);
        foreach (string file in _cartridgeFiles) Append(digest, file);
        Append(digest, Environment.Version.ToString());
        Append(digest, CultureInfo.CurrentCulture.Name);
        foreach (string path in EnumerateInputFiles().OrderBy(value => value, StringComparer.Ordinal))
        {
            Append(digest, path);
            if (Path.GetExtension(path).Equals(".s", StringComparison.OrdinalIgnoreCase))
                Append(digest, AssemblySourceRepository.HashSourceFile(path));
            else
            {
                using FileStream input = File.OpenRead(path);
                Append(digest, Convert.ToHexString(SHA256.HashData(input)));
            }
        }
        return Convert.ToHexString(digest.GetHashAndReset());
    }

    private IEnumerable<string> EnumerateInputFiles()
    {
        foreach (string path in EnumerateTree(_disassembly, codeOnly: false)) yield return path;
        foreach (string path in EnumerateTree(Path.Combine(_tools, "OracleImporter/Definitions"), codeOnly: false)) yield return path;
        foreach (string path in EnumerateTree(Path.Combine(_tools, "OracleImporter"), codeOnly: true)) yield return path;
        string project = Path.GetFullPath(Path.Combine(_tools, ".."));
        foreach (string file in new[] { "Directory.Build.props", "Directory.Build.targets", "global.json", "NuGet.Config" })
        {
            string path = Path.Combine(project, file);
            if (File.Exists(path)) yield return path;
        }
        string importerProject = Path.Combine(_tools, "OracleImporter/OracleImporter.csproj");
        foreach (var item in XDocument.Load(importerProject).Descendants("Compile"))
        {
            if (item.Attribute("Link") is null) continue;
            string include = (string?)item.Attribute("Include")
                ?? throw new InvalidDataException($"{importerProject}: linked source has no Include path.");
            string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(importerProject)!, include));
            if (Path.GetFileName(path) == "*.cs")
            {
                foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.cs").Order(StringComparer.Ordinal))
                    yield return file;
            }
            else yield return path;
        }
        string assembly = typeof(ImportCache).Assembly.Location;
        yield return assembly;
        foreach (string extension in new[] { ".deps.json", ".runtimeconfig.json" })
            yield return Path.ChangeExtension(assembly, extension);
        foreach (string file in _cartridgeFiles) yield return file;
    }

    private static IEnumerable<string> EnumerateTree(string root, bool codeOnly)
    {
        foreach (string file in Directory.EnumerateFiles(root))
        {
            if (Path.GetFileName(file) == ".git") continue;
            if (!codeOnly || Path.GetExtension(file) is ".cs" or ".csproj") yield return file;
        }
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            string name = Path.GetFileName(directory);
            if (name == ".git" || (codeOnly && name is "bin" or "obj")) continue;
            foreach (string file in EnumerateTree(directory, codeOnly)) yield return file;
        }
    }

    private static void Append(IncrementalHash digest, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> length = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        digest.AppendData(length);
        digest.AppendData(bytes);
    }

    private static string FingerprintOutputs(GeneratedAssetManifest manifest) =>
        Hash(JsonSerializer.SerializeToUtf8Bytes(manifest.Entries));

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private string? ContractHash() => _contract == null ? null : Hash(File.ReadAllBytes(_contract));

    private sealed record ImportCacheState(int Version, string Inputs, string Outputs, int AssetCount, string? Contract);
}
