using System.Collections;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

/// <summary>One import's parsed sources, partitioned by configured assembly symbols.</summary>
public sealed class ImportWorkspace(string root)
{
    private readonly ConcurrentDictionary<string, AssemblySourceRepository> _sources = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string, string, string), AssemblyNodeQueryResult[]> _queries = new();
    private int _nodeQueries;
    private int _labels;

    private AssemblySourceRepository Repository(string symbols) =>
        _sources.GetOrAdd(symbols, key => new AssemblySourceRepository(root, key.Split(';')));

    private AssemblySourceFile Open(string symbols, string path)
    {
        var repository = Repository(symbols);
        lock (repository) return repository.Open(path);
    }

    /// <summary>Index both case-sensitive global and bank-local ROM labels.</summary>
    public Hashtable ReadSymbols(string path)
    {
        var symbols = new Hashtable(StringComparer.Ordinal);
        var entry = new Regex(@"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        foreach (string line in File.ReadLines(path))
        {
            var match = entry.Match(line);
            if (!match.Success) continue;
            int bank = Convert.ToInt32(match.Groups[1].Value, 16);
            int address = Convert.ToInt32(match.Groups[2].Value, 16);
            string name = match.Groups[3].Value;
            int physical = address >= 0x8000 || bank == 0 ? address : bank * 0x4000 + (address & 0x3fff);
            Add(name, physical);
            Add($"bank:{bank:x2}:{name}", physical);
        }
        return symbols;

        void Add(string key, int physical)
        {
            if (symbols[key] is int previous && previous != physical) symbols["ambiguous:" + key] = 1;
            symbols[key] = physical;
        }
    }

    public string Text(string symbols, string path) => Open(symbols, path).Text;

    public string Label(string symbols, string path, string label)
    {
        Interlocked.Increment(ref _labels);
        return Open(symbols, path).GetLabelBlockText(label);
    }

    public int FindLine(string symbols, string path, int start, int end, string pattern, int occurrence)
    {
        Interlocked.Increment(ref _nodeQueries);
        return Open(symbols, path).FindSourceLine(start, end, pattern, occurrence);
    }

    public AssemblyNodeQueryResult[] Range(string symbols, string path, int start, int end)
    {
        Interlocked.Increment(ref _nodeQueries);
        return AssemblySourceQuery.SelectRange(Open(symbols, path), start, end).ToArray();
    }

    public AssemblyNodeQueryResult[] Nodes(string symbols, string command, string payload) =>
        _queries.GetOrAdd((symbols, command, payload), static (key, self) =>
        {
            Interlocked.Increment(ref self._nodeQueries);
            var (symbols, command, payload) = key;
            var fields = payload.Split('\0');
            var file = self.Open(symbols, fields[0]);
            return AssemblySourceQuery.Select(file, command, fields.ElementAtOrDefault(1), fields.ElementAtOrDefault(2))
                .Where(node => node.IsActive).ToArray();
        }, this);

    public string AssertReadOnce()
    {
        int files = 0, reads = 0;
        foreach (var repository in _sources.Values)
        {
            lock (repository)
            {
                repository.AssertReadOnce();
                files += repository.LoadedFiles.Count;
                reads += repository.PhysicalReadCount;
            }
        }
        return $"{files}\t{reads}\t{_labels}\t{_nodeQueries}";
    }

    // Independent producers can publish the same path. Preserve the last write
    // in the declared stage order even when the earlier producer finishes last.
    private readonly ConcurrentDictionary<string, int> _owners = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly object[] _locks = Enumerable.Range(0, 64).Select(_ => new object()).ToArray();

    public void Write(int stage, string path, byte[] data)
    {
        path = Path.GetFullPath(path);
        lock (_locks[(uint)_owners.Comparer.GetHashCode(path) % _locks.Length])
        {
            if (_owners.TryGetValue(path, out int owner) && owner > stage) return;
            _owners[path] = stage;
            string directory = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
            File.WriteAllBytes(path, data);
        }
    }

    public void WritePng(int stage, string path, int width, int height, byte[] pixels) =>
        Write(stage, path, GeneratedGrayscalePng.Encode(path, width, height, pixels));

    public void WriteBatch(int stage, Dictionary<string, byte[]> files) =>
        Parallel.ForEach(files, pair => Write(stage, pair.Key, pair.Value));
}
