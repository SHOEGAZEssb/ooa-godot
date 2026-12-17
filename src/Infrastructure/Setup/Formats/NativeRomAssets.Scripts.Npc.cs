using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadNpcDispatch()
    {
        var labels = _symbols.Files["npc-script-names"].ToDictionary(b => b.Lines[0] & BankMask, b => b.Label);
        string Script(int at) => labels[Word(at) & BankMask];
        var scripts = new StringBuilder("# id\tindex\tscript\n");
        void Family(int id, string name, int count)
        {
            for (int i = 0; i < count; i++) scripts.Append($"{id:x2}\t{i:x2}\t{Script(_symbols[name] + 2 * i)}\n");
        }
        Family(0x28, "interactionCode28@scriptTable", _ages ? 11 : 10);
        Family(0x2b, "interactionCode2b@scriptTable", 10);
        Family(0x35, "childScriptTable", 29);
        Table("cutscenes/family_actor_scripts", scripts.ToString());

        var motion = new StringBuilder("# kind\tindex\ty\tx\n");
        int bases = _symbols["childDetermineAnimationBase@animations"];
        int angles = _symbols["childHyperactiveMovementAngles"];
        for (int i = 0; i < 8; i++) motion.Append($"base\t{i}\t{_rom[bases + i]:x2}\t-\n");
        for (int i = 0; i < 4; i++) motion.Append($"angle\t{i}\t{_rom[angles + i]:x2}\t-\n");
        ReadOnlySpan<int> counts = [8, 4, 12, 2, 4];
        int index = 13;
        for (int list = 0; list < counts.Length; list++)
        {
            int p = _symbols["childLoadPositionListPointer@list" + list];
            for (int i = 0; i < counts[list]; i++, p += 2)
                motion.Append($"waypoint{list}\t{index++}\t{_rom[p]:x2}\t{_rom[p + 1]:x2}\n");
        }
        Table("cutscenes/family_child_motion", motion.ToString());
        if (_ages)
        {
            ReadConversations();
            return;
        }

        var selectors = new StringBuilder("# id\tvariant\tstate\tscript\tsource\n");
        foreach (var binding in _symbols.Files["npc-script-selectors"])
        {
            string[] identity = binding.Label.Split('\t');
            string target = binding.Lines.Count == 0 ? identity[4] : Script(binding.Lines[0]);
            selectors.Append($"{identity[0]}\t{identity[1]}\t{identity[2]}\t{target}\t{identity[3]}\n");
        }
        Table("npcs/selectors", selectors.ToString());
    }
}
