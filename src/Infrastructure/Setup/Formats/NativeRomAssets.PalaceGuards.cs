using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadPalaceGuards()
    {
        var buttons = new StringBuilder("# group\troom\tsubid\ty\tx\tgate-position\tangle\tsource\n");
        foreach (var actor in _placements.Where(obj => obj.Group == 1 && obj.Op == 2 && obj.Id == 0xbe))
        {
            int gate = _symbols["func_03_7493@table_7513"] + actor.Sub * 2;
            buttons.Append($"1\t{actor.Room:x2}\t{actor.Sub:x2}\t{actor.Y:x2}\t{actor.X:x2}\t{HexFields(gate, 2)}" +
                $"\tobjects/ages/mainData.s:{actor.Label};miscCutscenes.s:@table_7513\n");
        }
        Table("objects/palace_buttons", buttons.ToString());
        var headers = new StringBuilder("# subid\tspeed\tdirection\tsource\n");
        var commands = new StringBuilder("# subid\tindex\topcode\targ0\targ1\tsource\n");
        string[] opcodes = ["loop", "up", "right", "down", "left", "wait", "state"];
        foreach (var (label, mask) in new[] { ("ambiGuard_tossesLinkOut_scriptTable", 0), ("ambiGuard_attacksLink_scriptTable", 0x80) })
        {
            int dispatch = _symbols[label];
            for (int id = 0; id < (Pointer(dispatch, 0) - dispatch) / 2; id++)
            {
                string sub = (id | mask).ToString("x2"), source = $"ambiGuard.s:@subid{sub}";
                int pc = Pointer(dispatch, id);
                headers.Append($"{sub}\t{_rom[pc++]:x2}\t{_rom[pc++]}\t{source}\n");
                int first = pc;
                for (int i = 0; ; i++)
                {
                    int op = _rom[pc++];
                    if (op >= opcodes.Length || (op == 0 && Pointer(pc, 0) != first))
                        throw new InvalidDataException($"Unsupported patrol instruction 0x{op:x2} at 0x{pc - 1:x}");
                    int operand = op == 0 ? 0 : _rom[pc++];
                    string second = op == 6 ? _rom[pc++].ToString("x2") : "";
                    string args = op switch
                    {
                        0 => "@@loop", 5 => operand.ToString(), 6 => $"{operand}, ${second}", _ => $"${operand:x2}"
                    };
                    string command = $"ms_{opcodes[op]}".PadRight(9) + args;
                    commands.Append($"{sub}\t{i}\t{opcodes[op]}\t{operand:x2}\t{second}\t{source}:{command}\n");
                    if (op == 0) break;
                }
            }
        }
        Table("objects/ambi_guard_patrols", headers.ToString());
        Table("objects/ambi_guard_movement_commands", commands.ToString());
    }
}
