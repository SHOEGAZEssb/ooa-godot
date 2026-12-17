using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSimpleBridge()
    {
        string label = _ages ? "interaction6b_bridgeToNuunSimpleScript" : "simpleScript_unblockingD3Dam";
        int first = _symbols[label];
        int end = _symbols[_ages ? "interaction6b_subid10Script" : "simpleScript_waterfallEmptyingAboveD4"];
        if (first < 0 || first >= end || end > _rom.Length || first / BankSize != (end - 1) / BankSize)
            throw new System.IO.InvalidDataException($"Invalid bounds for {label}.");
        var rows = new StringBuilder("# order\topcode\ta\tb\tc\td\tsource\n");
        int order = 0;
        for (int p = first; p < end; )
        {
            string source = $"{label}+${p - first:x2}";
            int op = _rom[p++];
            int n = op switch
            {
                0 => 0, 1 or 2 => 1, 3 => 2, 4 or 7 => 4, 5 => 3,
                _ => throw new System.IO.InvalidDataException($"Unknown simple script opcode ${op:x2} at {source}.")
            };
            if (p + n > end || (op == 0) != (p + n == end))
                throw new System.IO.InvalidDataException($"Truncated command or misplaced end at {source}.");
            if (op is 5 or 7 && (_ages || _rom[p] == 0 || (_rom[p + 1] & 15) + _rom[p] > 10 || _rom[p + 1] >= 0x80))
                throw new System.IO.InvalidDataException($"Invalid overworld tile row at {source}.");
            if (n == 4 && _rom[p + 3] > 3)
                throw new System.IO.InvalidDataException($"Invalid interleave direction at {source}.");
            rows.Append($"{order++}\t{op}");
            for (int i = 0; i < 4; i++) rows.Append($"\t{(i < n ? _rom[p++] : 0)}");
            rows.Append($"\t{source}\n");
        }
        Table(_ages ? "objects/nuun_bridge_commands" : "objects/floodgate_commands", rows.ToString());
    }
}
