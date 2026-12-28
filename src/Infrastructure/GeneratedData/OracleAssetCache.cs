using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Oracles;

// cache immutable pack data for the session. Copy mutable layouts and palettes per consumer.
internal static class OracleAssetCache
{
    private static readonly ConcurrentDictionary<string, Lazy<byte[]>> Bytes = new(StringComparer.Ordinal);
    // Source bytes and tokenized tables are immutable for this process.
    // Publish a completed pack traversal only after every source was prepared.
    private static readonly ConcurrentDictionary<string, string[]> PreparedImages = new(StringComparer.Ordinal);

    internal static byte[] ReadBytes(string path) => (byte[])ReadShared(path).Clone();

    private static byte[] ReadShared(string path)
    {
        _ = OracleAssetPack.RootFor(path);
        return Bytes.GetOrAdd(path, static key => new Lazy<byte[]>(() =>
        {
            if (!FileAccess.FileExists(key))
                throw new InvalidOperationException($"Generated asset '{key}' does not exist.");
            return FileAccess.GetFileAsBytes(key);
        }, LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    // only file I/O and managed data run here; no nodes, images or GPU resources.
    internal static string[] Preload(string root, CancellationToken cancellation)
    {
        if (OracleAssetPack.RootFor(root + "preload") != root)
            throw new ArgumentException($"Preload requires a pack root: {root}.", nameof(root));
        cancellation.ThrowIfCancellationRequested();
        if (PreparedImages.TryGetValue(root, out string[]? prepared))
            return (string[])prepared.Clone();
        var images = new HashSet<string>(StringComparer.Ordinal);
        var sources = new List<string>();
        Visit(root);
        Parallel.ForEach(sources, new ParallelOptions
        {
            CancellationToken = cancellation,
            MaxDegreeOfParallelism = 4
        }, path =>
        {
            _ = ReadShared(path);
            if (path.EndsWith(".tsv", StringComparison.Ordinal))
                _ = GeneratedTableSource.Load(path);
        });
        var orderedImages = new List<string>(images);
        orderedImages.Sort(StringComparer.Ordinal);
        cancellation.ThrowIfCancellationRequested();
        return (string[])PreparedImages.GetOrAdd(root, orderedImages.ToArray()).Clone();

        void Visit(string directory)
        {
            cancellation.ThrowIfCancellationRequested();
            using DirAccess dir = DirAccess.Open(directory) ??
                throw new InvalidOperationException($"Cannot read generated directory '{directory}'.");
            foreach (string file in dir.GetFiles())
            {
                cancellation.ThrowIfCancellationRequested();
                string path = directory + file;
                if (file.EndsWith(".tsv", StringComparison.Ordinal) ||
                    file.EndsWith(".bin", StringComparison.Ordinal) ||
                    file.EndsWith(".2bpp", StringComparison.Ordinal))
                {
                    sources.Add(path);
                }
                else if (ImageResourcePath(path) is string image)
                    images.Add(image);
            }
            foreach (string child in dir.GetDirectories())
                Visit(directory + child + "/");
        }
    }

    internal static string? ImageResourcePath(string path) =>
        path.EndsWith(".png", StringComparison.Ordinal) ? path :
        path.EndsWith(".png.import", StringComparison.Ordinal) ? path[..^7] :
        path.EndsWith(".png.remap", StringComparison.Ordinal) ? path[..^6] : null;
}
