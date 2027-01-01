using System.Collections.Concurrent;

namespace Oracles;

/// <summary>Native partData graphics headers, independent of room and subtype.</summary>
internal sealed class PartGraphicsHeaders
{
    private static readonly ConcurrentDictionary<string, Lazy<PartGraphicsHeaders>> Packs = new(StringComparer.Ordinal);
    internal static PartGraphicsHeaders For(string root) => Packs.GetOrAdd(root, static key => new(() => new(key))).Value;
    private readonly byte[] _headers, _oamFlags;
    private PartGraphicsHeaders(string root)
    {
        _headers = OracleAssetCache.ReadBytes(root + "metadata/part_graphics_headers.bin");
        _oamFlags = OracleAssetCache.ReadBytes(root + "metadata/part_oam_flags.bin");
        int count = OracleAssetPack.GameFor(root) == OracleGame.Ages ? 0x5b : 0x54;
        if (_headers.Length != count || _oamFlags.Length != count) throw new InvalidOperationException($"{root}: invalid partData graphics header count.");
    }
    internal byte Get(int id) => _headers[id];
    internal byte GetInitialOamFlags(int id) => _oamFlags[id];
    internal int GetRenderOamFlags(int id, int renderPalette) =>
        (GetInitialOamFlags(id) & 0xf8) | renderPalette;
}
