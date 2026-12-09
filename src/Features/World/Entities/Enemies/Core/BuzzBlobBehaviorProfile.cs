namespace Oracles;

internal sealed record BuzzBlobBehaviorProfile(
    int Speed, int AngleMask, int DurationMask, int DurationBase,
    int ShockFrames, int TextBase, int TextMask)
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, BuzzBlobBehaviorProfile> Packs = new();
    private readonly Dictionary<int, string> _texts = new();

    internal static BuzzBlobBehaviorProfile For(string assetRoot) => Packs.GetOrAdd(assetRoot, Load);
    internal string CukemanText(int id) => _texts.TryGetValue(id, out var text)
        ? text : throw new InvalidOperationException($"Missing Cukeman text ${id:x4}.");

    private static BuzzBlobBehaviorProfile Load(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/buzzblob_behavior.tsv",
            new("Buzz Blob behavior", GeneratedTableKeySemantics.Unique,
                ["speed", "angle-mask", "duration-mask", "duration-base", "shock-frames", "text-base", "text-mask", "source"],
                ["source"], headerRequired: true)).SingleRow();
        _ = row.RequiredString(7);
        var profile = new BuzzBlobBehaviorProfile(row.UnsignedDecimal(0), row.UnsignedDecimal(1),
            row.UnsignedDecimal(2), row.UnsignedDecimal(3), row.UnsignedDecimal(4), row.HexWord(5), row.UnsignedDecimal(6));
        var texts = GeneratedTable.Load(root + "objects/cukeman_text.tsv",
            new("Cukeman dialogue", GeneratedTableKeySemantics.Unique,
                ["text-id", "text-base64", "source"], ["text-id"], headerRequired: true));
        foreach (var entry in texts.Rows)
        {
            int id = entry.HexWord(0);
            if (id < profile.TextBase || id > profile.TextBase + profile.TextMask)
                throw entry.Invalid(0, "Cukeman text within the enemyCode18 range");
            _ = entry.RequiredString(2);
            profile._texts.Add(id, entry.Base64Utf8(1));
        }
        if (profile._texts.Count != profile.TextMask + 1)
            throw new InvalidOperationException($"{root}: incomplete Cukeman dialogue range.");
        return profile;
    }
}
