using System.Collections;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static class ImportWorkspace
{
    /// <summary>Index both case-sensitive global and bank-local ROM labels.</summary>
    internal static Hashtable ReadSymbols(string path)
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
}
