using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadDungeonParts()
    {
        var rows = new StringBuilder("# owner\ttable\tindex\tvalue-a\tvalue-b\tsource\n");
        void State(string owner, params int[] values)
        {
            for (int i = 0; i < values.Length; i++)
                rows.Append($"{owner}\tstate-profile\t{i}\t{values[i]}\t0\tobject_code/common/enemies/{owner}.s:state-entry-operands+{i:x2}\n");
        }
        int Gel(int offset) => Operand("enemyCode43", offset);
        int Zol(int offset) => Operand("enemyCode34", offset);
        State("gel", Gel(0x3a), Gel(0x50), Gel(0x5d), Gel(0x64), Gel(0x8c),
            unchecked((short)Word(_symbols["enemyCode43"] + 0xef)), Gel(0xfb), Gel(0xa7));
        State("zol", Zol(0x6e), unchecked((short)Word(_symbols["enemyCode34"] + 0x74)),
            Zol(0x97), Zol(0x4f), Zol(0x7f), Zol(0xa2), Zol(0x47), Zol(0xf8), Zol(0x12e), Zol(0x135),
            Zol(0x13c), Zol(0x16b), Zol(0x189), Zol(0x19f), _symbols["zol_state_uninitialized"] / BankSize);
        Table("objects/gel_zol", rows.ToString());

        int radii = Operand("partData", 3 * 8 + 2);
        int background = Operand("partCode03", 0x28), collision = Operand("objectMakeTileSolid", 4), mask = Operand("partCode03", 0x2e);
        string orb = _ages ? "object_code/common/parts/orb.s:@state0;code/bank0.s:objectMakeTileSolid;data/ages/partData.s:partData+0018" : "object_code/common/parts/orb.s;data/seasons/partData.s:partData+0018";
        Table("objects/part_orb_initialization", "# id\tbackground-tile\ttile-collision\tsubid-mask\tradius-y\tradius-x\tsource\n" +
            $"03\t{background:x2}\t{collision:x2}\t{mask:x2}\t{radii >> 4:x2}\t{radii & 15:x2}\t{orb}\n");

        int Bead(int offset) => Operand("partCode53", offset);
        int delete = Word(_symbols["partCode53"] + 7);
        Table("objects/blue_energy_bead", "# id\tcount\tspeed\tradius\tdelay-mask\tdelete-address\tsource\n" +
            $"{Bead(0x7c):x2}\t{Bead(0x75):x2}\t{Bead(0x52):x2}\t{Bead(0xa8):x2}\t{Bead(0x65):x2}\t{delete:x4}\t" +
            "object_code/common/parts/blueEnergyBead.s:partCode53/createEnergySwirlGoingIn_body" + "\n");

        string Essence(int i, bool includeText)
        {
            byte[] warp = Bytes("interaction7f_subid00@essenceWarps", 4, i * 4);
            var entry = new StringBuilder($"{i}\t");
            if (includeText)
            {
                int id = Operand("interaction7f_subid00@getEssenceTextTable", i);
                entry.Append($"{id:x4}\t");
                if (_ages)
                {
                    string text = RawDialogue(id);
                    int start = text.IndexOf(@"\pos(", StringComparison.Ordinal);
                    if (start < 0 || start + 7 > text.Length)
                        throw new System.IO.InvalidDataException($"Missing essence text position for TX_{id:x4}.");
                    entry.Append($"{text[start + 5]}\t{Base64(text.Remove(start, 7))}\t");
                }
                else entry.Append($"{Base64(Dialogue(id))}\t");
            }
            entry.Append($"{warp[0] & 0x7f:x}\t{warp[1]:x2}\t{warp[2]:x2}\t{warp[3]:x2}\t");
            if (_ages) entry.Append("object_code/common/interactions/");
            entry.Append("essence.s:");
            if (includeText) entry.Append("@getEssenceTextTable/");
            return entry.Append("@essenceWarps\n").ToString();
        }
        if (_ages)
        {
            Table("objects/skull_dungeon_essence", "# index\ttext-id\ttext-position\tmessage-base64\tdestination-group\tdestination-room\tdestination-position\tdestination-transition\tsource\n" + Essence(3, true));
            Table("objects/crown_dungeon_essence", "# index\ttext-id\ttext-position\tmessage-base64\tdestination-group\tdestination-room\tdestination-position\tdestination-transition\tsource\n" + Essence(4, true));
            Table("objects/mermaid_dungeon_essence", "# index\ttext-id\ttext-position\tmessage-base64\tdestination-group\tdestination-room\tdestination-position\tdestination-transition\tsource\n" + Essence(5, true));
            Table("objects/jabu_dungeon_essence", "# index\tdestination-group\tdestination-room\tdestination-position\tdestination-transition\tsource\n" + Essence(6, false));
            Table("objects/ancient_tomb_essence", "# index\tdestination-group\tdestination-room\tdestination-position\tdestination-transition\tsource\n" + Essence(7, false));
        }
        else
        {
            Table("objects/dungeon_essences", "# index\ttext-id\ttext-base64\tdestination-group\tdestination-room\tdestination-position\tdestination-transition\tsource\n" +
                Essence(0, true) + Essence(1, true) + Essence(2, true) + Essence(3, true) + Essence(4, true) + Essence(5, true) + Essence(6, true) + Essence(7, true));
        }
    }
}
