using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private int PartOamBank => _ages ? 0x14 : 0x13;
    private void ReadSeedTrees()
    {
        const int seedTree = 0x5a, part = 0x10, seedTreasure = 0x20, noSatchel = 0x35;
        string Text(int id) => Base64(Regex.Replace(RawDialogue(id), @"\\pos\(\d\)", ""));
        var types = new StringBuilder("# type\ttreasure-id\ttile-base\tpalette\tintro-text-id\tintro-message-base64\n");
        int tileBase = _rom[_symbols["partData"] + part * 8 + 5];
        for (int type = 0; type < 5; type++)
        {
            int id = _rom[_symbols["partCode10@textIndices"] + type], p = _symbols["partCode10@oamData"] + 2 * type;
            types.Append($"{type}\t{seedTreasure + type:x2}\t{tileBase + _rom[p]}\t{_rom[p + 1]}\t{id:x4}\t{Text(id)}\n");
        }
        Table("metadata/seed_tree_types", types.ToString());
        int frame = Pointer(_symbols["part10Animations"], 1);
        var visual = new StringBuilder("# sprite\tanimation\tno-satchel-message-base64\n");
        visual.Append($"spr_common_items\t{_rom[frame]}@");
        AppendOam(visual, Address(PartOamBank, Word(_symbols["part10OamDataPointers"] + _rom[frame + 1])));
        visual.Append($"\t{Text(noSatchel)}\n");
        Table("metadata/seed_tree_visual", visual.ToString());
        var refills = new StringBuilder("# index\tgroup\troom\tbit-index\n");
        for (int i = 0, p = _symbols["seedTreeRefillLocations"]; i < (_ages ? 16 : 8); i++, p += 2)
            refills.Append($"{i}\t{(_rom[p + 1] & 1)}\t{_rom[p]:x2}\t{(_ages ? i : 7 - i)}\n");
        Table("metadata/seed_tree_refills", refills.ToString());
        var trees = new StringBuilder("# group\troom\torder\tid\tsubid\tseed-type\trefill-index\tseason\tsource\n");
        foreach (var obj in _placements)
        {
            if (obj.Op != 7 || obj.Id != seedTree) continue;
            int type = obj.Sub >> 4, bit = obj.Sub & 15, season = -1;
            if (!_ages)
            {
                int p = _symbols["enemyCode5a@treeDataTable"] + 3 * obj.Sub;
                type = _rom[p];
                season = _rom[p + 1];
                bit = BitOperations.TrailingZeroCount(_rom[p + 2]);
            }
            trees.Append($"{obj.Group}\t{obj.Room:x2}\t{obj.Order}\t{obj.Id:x2}\t{obj.Sub:x2}\t{type}\t{bit}\t{season}\tobjects/{_game}/mainData.s:{obj.Label}\n");
        }
        Table("objects/seed_trees", trees.ToString());
        if (_ages)
            _files.Add("common/metadata/seed_tree_constants.tsv", Encoding.UTF8.GetBytes(
                "# key\tvalue\ntree-top-left-tile\t110\nseed-count\t3\ncollision-radius-y\t3\ncollision-radius-x\t3\n" +
                "link-radius\t6\ninitial-speed-z\t-320\nspeed-raw\t40\ngravity\t32\ncollision-delay\t2\n" +
                $"treasure-parameter\t6\ncollection-sound\t94\nno-satchel-text-id\t{noSatchel}\n" +
                "initial-refill-byte-0\t240\ninitial-refill-byte-1\t255\n"));
    }
}
