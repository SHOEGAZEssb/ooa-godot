namespace Oracles;

/// <summary>ROM interactionData graphics indices and full initial OAM flags, before dynamic VRAM slot placement.</summary>
internal sealed class InteractionGraphicsHeaders
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<InteractionGraphicsHeaders>> Packs =
        new(StringComparer.Ordinal);
    internal static InteractionGraphicsHeaders For(string root) =>
        Packs.GetOrAdd(root, static path => new Lazy<InteractionGraphicsHeaders>(() => new(path))).Value;

    private readonly Dictionary<byte, List<(byte SubId, byte Header, byte OamFlags)>> _headers = [];

    private InteractionGraphicsHeaders(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/interaction_graphics_headers.tsv",
            new("interactionData graphics indices", GeneratedTableKeySemantics.Unique,
                ["id", "subid", "header", "oam-flags"], ["id", "subid"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            byte id = (byte)row.HexByte(0), subId = (byte)row.HexByte(1);
            if (!_headers.TryGetValue(checked((byte)id), out var variants))
                _headers.Add(id, variants = []);
            if (variants.Count == 0 ? subId != 0 : subId <= variants[^1].SubId)
                throw row.Invalid(1, "an ascending subtype range starting at zero");
            variants.Add((subId, (byte)row.HexByte(2), (byte)row.HexByte(3)));
        }
    }

    internal byte Get(int id, int subId) => Resolve(id, subId).Header;
    internal byte GetInitialOamFlags(int id, int subId) => Resolve(id, subId).OamFlags;
    internal int GetRenderOamFlags(int id, int subId, int renderPalette) =>
        (GetInitialOamFlags(id, subId) & 0xf8) | renderPalette;

    private (byte Header, byte OamFlags) Resolve(int id, int subId)
    {
        if (!_headers.TryGetValue(checked((byte)id), out var variants))
            throw new NotSupportedException($"interactionData: no graphics index for interaction ${id:x2}.");
        (byte Header, byte OamFlags) result = default;
        foreach (var variant in variants)
        {
            if (variant.SubId > subId) break;
            result = (variant.Header, variant.OamFlags);
        }
        return result;
    }
}
