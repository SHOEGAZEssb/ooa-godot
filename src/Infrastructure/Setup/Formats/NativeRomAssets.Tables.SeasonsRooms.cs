using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSeasonsRooms()
    {
        if (_ages) return;
        int Extend(int offset) => Operand("interactionCodedc_subid0@state1", offset);
        int Retract(int offset) => Operand("interactionCodedc_subid0@state3", offset);
        byte[] positions = Bytes("table_675a", Extend(8));
        int puff = Operand("func_6744", 20);
        Table("objects/timed_bridge", "# positions\tbridge-tile\tgap-tile\textend-ticks\thold-ticks\tretract-ticks\n" +
            $"{string.Join(',', positions)}\t{Extend(18)}\t{Retract(19)}\t{puff}\t{Extend(27)}\t{Retract(24)}\n");

        var rows = new StringBuilder("# group\troom\tsubid\tposition\tsave-address\trewards\tsource\n");
        string rewards = string.Join(',', Bytes("interactionCode1d@state1@chosenRupeeVal", 16));
        int grid = _symbols["interactionCode1d@state0@rupeeRoomTable"];
        foreach (var (subid, room) in new[] { (0, 0x2e), (1, 0xbb) })
        {
            int p = grid + subid * 3;
            rows.Append($"4\t{room:x2}\t{subid}\t{_rom[p]:x2}\t{Word(p + 1):x4}\t{rewards}\ttileReplacement_group4Map{room:x2}\n");
        }
        Table("objects/rupee_rooms", rows.ToString());

        rows.Clear().Append("# room\tceiling-masks\tsource\n");
        foreach (string label in new[] { "trampoline_group4Room3e", "trampoline_group4Room3f", "trampoline_group4Room43" })
        {
            var masks = Enumerable.Range(0, 11).Select(y => Word(_symbols[label] + y * 2));
            rows.Append($"{label[^2..]}\t{string.Join(',', masks)}\t{label}\n");
        }
        Table("objects/trampoline_ceilings", rows.ToString());

        rows.Clear().Append("# subid\ttreasure\ttreasure-subid\tcompletion-text-id\tcompletion-message-base64\tsource\n");
        void Treasure(int subid, string label, int completion = 0, int loadBc = 0)
        {
            if (Operand(label, loadBc) != 0x01)
                throw new System.IO.InvalidDataException($"Seasons $6b:${subid:x2} {label} expected ld bc at +${loadBc:x2}.");
            string message = completion == 0 ? "" : Base64(Dialogue(completion));
            rows.Append($"{subid:x2}\t{Operand(label, loadBc + 2):x2}\t{Operand(label, loadBc + 1):x2}\t{completion:x4}\t{message}\tobject_code/seasons/interactions/miscellaneous1.s:{label}\n");
        }
        Treasure(0x0a, "staticHeartPiece", Operand("updateTextbox@standardTextStatef", 19));
        Treasure(0x19, "staticGashaSeed");
        Treasure(0x1f, "sidescrollingStaticGashaSeed");
        Treasure(0x20, "sidescrollingStaticSeedSatchel");
        Treasure(0x21, "mtCuccoBananaTree", loadBc: 0x0f);
        Table("objects/static_treasures", rows.ToString());
    }
}
