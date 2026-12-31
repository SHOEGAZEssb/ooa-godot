using System.Collections.Concurrent;

namespace Oracles;

/// <summary>Native itemData graphics headers, independent of room and subtype.</summary>
internal sealed class ItemGraphicsHeaders
{
    private static readonly ConcurrentDictionary<string, Lazy<ItemGraphicsHeaders>> Packs = new(StringComparer.Ordinal);
    internal static ItemGraphicsHeaders For(string root) => Packs.GetOrAdd(root, static key => new(() => new(key))).Value;
    private readonly byte[] _headers;
    private readonly byte[] _oamFlags;
    private ItemGraphicsHeaders(string root)
    {
        _headers = OracleAssetCache.ReadBytes(root + "metadata/item_graphics_headers.bin");
        _oamFlags = OracleAssetCache.ReadBytes(root + "metadata/item_oam_flags.bin");
        if (_headers.Length != 0x2b || _oamFlags.Length != 0x2b) throw new InvalidOperationException($"{root}: invalid itemData graphics header count.");
    }
    internal byte Get(int id) => _headers[id];
    internal byte GetInitialOamFlags(int id) => _oamFlags[id];
}
