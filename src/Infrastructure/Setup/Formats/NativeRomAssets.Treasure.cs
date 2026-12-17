using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadTreasureTables()
    {
        const int recordSize = 7;
        string source = $"data/{_game}/treasureDisplayData.s";
        var blocks = _symbols.Files[source];
        var variables = _symbols.Addresses.Where(kv => kv.Key.StartsWith("treasure-variable:", StringComparison.Ordinal))
            .ToDictionary(kv => kv.Value, kv => kv.Key.Split(':')[1]);
        string Variable(int address) => address == 0 ? "$00" : variables[0xc600 + address];
        const string fields = "treasure-id\tleft-sprite\tleft-palette\tright-sprite\tright-palette\textra-mode\ttext-low";
        var records = new StringBuilder("# table\tindex\t" + fields + "\n");
        var prefixes = new StringBuilder("# table\t" + fields + "\tsource\n");
        var selectors = new StringBuilder("# index\ttreasure-id\tvariable\ttable\tindex-bias\tsource\n");
        var tables = new List<(string Name, int Bias)>();
        var seen = new HashSet<string>();
        for (int i = 0; i < blocks[1].Lines.Count; i++)
        {
            int p = Pointer(_symbols["treasureDisplayData2"], i);
            var block = blocks.Skip(2).Single(b => _symbols[b.Label] - p is 0 or recordSize);
            string label = block.Label;
            int start = _symbols[label];
            tables.Add((label, (p - start) / recordSize));
            if (start != p) prefixes.Append($"{label}\t{HexFields(p, recordSize)}\t{source}:{label}-7\n");
            if (!seen.Add(label)) continue;
            for (int row = 0; row < block.Lines.Count; row++)
                records.Append($"{label}\t{row}\t{HexFields(start + row * recordSize, recordSize)}\n");
        }
        for (int i = 0, p = _symbols["treasureDisplayData1"]; _rom[p] != 0; i++, p += 3)
        {
            var (name, bias) = tables[_rom[p + 2]];
            selectors.Append($"{i}\t{_rom[p]:x2}\t{Variable(_rom[p + 1])}\t{name}\t{bias}\t{source}:treasureDisplayData1+{3 * i:x2}\n");
        }
        Table("metadata/treasure_display", records.ToString());
        Table("metadata/treasure_display_prefixes", prefixes.ToString());
        Table("metadata/treasure_display_selectors", selectors.ToString());
        var behaviours = new StringBuilder("# treasure-id\tvariable\tmode\tsound\n");
        for (int id = 0, p = _symbols["treasureCollectionBehaviourTable"]; id < 0x68; id++, p += 3)
        {
            string sound = _rom[p + 2] switch
            {
                0 => "SND_NONE", 0x4c => "SND_GETITEM", 0x5e => "SND_GETSEED", 0x10 => "MUS_GET_ESSENCE",
                _ => throw new InvalidDataException($"Unsupported collection sound at {p:x}.")
            };
            behaviours.Append($"{id:x2}\t{Variable(_rom[p])}\t{_rom[p + 1]:x2}\t{sound}\n");
        }
        Table("metadata/treasure_behaviours", behaviours.ToString());
        Triples("extra_items", "extraItemsToAddTable", "additional-treasure-id\tparameter");
        Triples("removed_items", "itemsToRemoveTable", "first-treasure-id\tsecond-treasure-id");
        var maturity = new StringBuilder("# treasure-id\tmode\tamount\n");
        const int heartRefill = 0x29;
        for (int p = _symbols["checkIncreaseGashaMaturityForGettingTreasure@data"]; _rom[p] != 0; p += 2)
            maturity.Append($"{_rom[p]:x2}\t{(_rom[p] == heartRefill ? "parameter" : "fixed")}\t{_rom[p + 1]}\n");
        Table("metadata/treasure_gasha_maturity", maturity.ToString());

        void Triples(string path, string label, string columns)
        {
            var rows = new StringBuilder("# treasure-id\t" + columns + "\n");
            for (int p = _symbols["giveTreasure_body@" + label]; _rom[p] != 0; p += 3)
                rows.Append(HexFields(p, 3)).Append('\n');
            Table("metadata/treasure_" + path, rows.ToString());
        }
    }
}
