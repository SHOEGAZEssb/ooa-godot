using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadGasha()
    {
        const string prefix = "interactionCodeb6@";
        const int classes = 5, rewardCount = 10, phases = 9;
        var weights = new StringBuilder("# rank\tclass\tw0\tw1\tw2\tw3\tw4\tw5\tw6\tw7\tw8\tw9\n");
        var tiers = new StringBuilder("# tier\tindex\tring\n");
        int[] ranks = Enumerable.Range(0, classes).Select(i => _symbols[$"{prefix}rank{i}Spot"]).ToArray();
        for (int rank = 0; rank < classes; rank++)
        {
            for (int level = 0; level < classes; level++)
            {
                var values = _rom.AsSpan(ranks[rank] + rewardCount * level, rewardCount).ToArray();
                weights.Append($"{rank}\t{level}\t{string.Join('\t', values)}\n");
            }
            int tier = _symbols[$"ringTierTable@tier{rank}"];
            for (int i = 0; i < (rank == 4 ? 2 : 8); i++)
                tiers.Append($"{rank}\t{i}\t{_rom[tier + i]:x2}\n");
        }
        Table("metadata/gasha_probabilities", weights.ToString());
        Table("metadata/gasha_ring_tiers", tiers.ToString());

        var spots = new StringBuilder("# group\troom\tsubid\ty\tx\trank\tground\treplacement\n");
        foreach (var obj in _placements.Where(obj => obj.Op == 2 && obj.Id == 0xb6))
        {
            int id = obj.Sub;
            int rank = Array.IndexOf(ranks, RelativePointer(prefix + "gashaSpotRanks", id));
            string ground = _rom[_symbols[prefix + "gfxHeaderToLoadWhenTreeDisappears"] + id] switch
            {
                0x3d => "grass", 0x3e => "sand", 0x3f => "dirt",
                _ => throw new InvalidDataException($"Unknown Gasha ground for spot {id:x2}.")
            };
            string replacement = _ages ? _rom[_symbols[prefix + "tileReplacements"] + id].ToString("x2") : "-";
            spots.Append($"{obj.Group}\t{obj.Room:x2}\t{id:x2}\t{obj.Y:x2}\t{obj.X:x2}\t{rank}\t{ground}\t{replacement}\n");
        }
        Table("objects/gasha_spots", spots.ToString());
        var frames = new StringBuilder("# phase\tsource-start\tsource-count\tdestination-start");
        const int tileCount = 16, tileBytes = 16, buffer = 0xd800, destination = 0x9200;
        for (int i = 0; i < tileCount; i++) frames.Append($"\tt{i}");
        frames.Append('\n');
        for (int phase = 0; phase < phases; phase++)
        {
            int p = _symbols[$"uncmpGfxHeader{0x20 + phase:x2}"];
            int start = (BigWord(p + 1) - buffer) / tileBytes;
            int target = (BigWord(p + 3) - destination) / tileBytes;
            int frame = RelativePointer(prefix + "treeDisappearanceFrames", phase);
            frames.Append($"{phase + 1}\t{start}\t{_rom[p + 5] + 1}\t{target}\t{HexFields(frame, tileCount)}\n");
        }
        Table("metadata/gasha_disappearance", frames.ToString());
        // gashaTree.s: both PART $17 variants use the same hit mask and gravity.
        int gravity = Operand("partCode17@substate1", 1);
        byte[] masks = Bytes("table_501e", 8);
        int hitMask = Word(_symbols["table_501e"]);
        if (gravity != Operand("partCode17@substate2", 1) ||
            hitMask != 0x03f0 || Word(_symbols["table_501e"] + 2) != 0 ||
            !masks.AsSpan(0, 4).SequenceEqual(masks.AsSpan(4)))
            throw new InvalidDataException($"{_game} PART $17: unexpected gashaTree.s hit masks or gravity.");
        Table("metadata/gasha_constants", "# key\tvalue\n" +
            $"soft-soil\t{_rom[_symbols[prefix + "unearthed"] - 2]}\n" +
            $"planted-soil\t{_rom[_symbols["roomTileChangesAfterLoad08@sproutLayout"] + 2]}\n" +
            $"tree-top-left\t{_rom[_symbols["roomTileChangesAfterLoad08@treeLayout"] + 2]}\n" +
            "sprout-kills\t20\nnut-kills\t40\nharvest-maturity-cost\t200\nroom-load-maturity\t5\n" +
            $"nut-speed-raw\t40\nnut-speed-z\t-320\nnut-gravity\t32\ndisappearance-period\t8\ndisappearance-phases\t{phases}\n" +
            $"tree-hit-mask\t{hitMask}\ntree-gravity\t{gravity}\ntree-mode\t{PartMode(0x17)}\n");
    }
}
