namespace Oracles;

/// <summary>ROM interactionData graphics indices, before dynamic VRAM slot placement.</summary>
internal sealed class InteractionGraphicsHeaders
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<InteractionGraphicsHeaders>> Packs =
        new(StringComparer.Ordinal);
    internal static InteractionGraphicsHeaders For(string root) =>
        Packs.GetOrAdd(root, static path => new Lazy<InteractionGraphicsHeaders>(() => new(path))).Value;

    private readonly Dictionary<byte, List<(byte SubId, byte Header)>> _headers = [];

    private InteractionGraphicsHeaders(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/interaction_graphics_headers.tsv",
            new("interactionData graphics indices", GeneratedTableKeySemantics.Unique,
                ["id", "subid", "header"], ["id", "subid"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            byte id = (byte)row.HexByte(0), subId = (byte)row.HexByte(1);
            if (!_headers.TryGetValue(checked((byte)id), out var variants))
                _headers.Add(id, variants = []);
            if (variants.Count == 0 ? subId != 0 : subId <= variants[^1].SubId)
                throw row.Invalid(1, "an ascending subtype range starting at zero");
            variants.Add((subId, (byte)row.HexByte(2)));
        }
    }

    internal byte Get(int id, int subId)
    {
        if (!_headers.TryGetValue(checked((byte)id), out var variants))
            throw new NotSupportedException($"interactionData: no graphics index for interaction ${id:x2}.");
        byte header = 0;
        foreach (var variant in variants)
        {
            if (variant.SubId > subId) break;
            header = variant.Header;
        }
        return header;
    }
}
