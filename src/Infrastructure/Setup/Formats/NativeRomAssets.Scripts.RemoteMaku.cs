using System;
using System.IO;
using System.Linq;
using System.Text;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private (int Standard, int Linked) RemoteMakuText(ScriptSite site)
    {
        int Helper(int pc) => Address(0x15, Word(pc + 1));
        int show = Helper(site.Offset);
        int setText = Helper(show), modify = Helper(setText + 4), offset = Helper(modify + 5);
        int tableStart = Address(0x15, Word(modify + 9));
        int variant = _rom[offset + 5] - 1 - _rom[offset + 10];
        int text = (_rom[show + 6 + _rom[show + 4]] << 8) | (_rom[site.Group] + _rom[site.Offset + 3]);
        return (text, text + _rom[tableStart + variant]);
    }

    private void ReadRemoteMaku()
    {
        const string prefix = "remote-maku/";
        const string header = "# group\troom\tid\tsubid\tvar03\tessence-mask\trequired-treasure\troom-flag\tstandard-text-id\tlinked-text-id\tstandard-map-text\tlinked-map-text\tmusic\thud-lock-byte\tfade-delay\tfade-frames\tinitial-wait\tconfetti-hold1\tconfetti-hold2\tpost-text-wait\tconfetti-pieces\tspawn-delays\tpositions-and-accelerations\ty-offset-fixed\tsparkle-initial-delay\tsparkle-repeat-delay\tsound-counter\tsound\ty-speed-limit\tx-speed-limit\tdelete-y\tconfetti-kind\tsound-initial-counter\tinitial-speed-y\tinitial-speed-x\tacceleration-x";
        foreach (var (key, records) in _symbols.Files.Where(x => x.Key.StartsWith(prefix, StringComparison.Ordinal)))
        {
            string table = key[prefix.Length..], room = records[0].Label;
            string commands = "cutscenes/" + table.Replace("_event", "_commands") + ".tsv";
            var program = _symbols.Scripts.Single(s => s.Path == commands);
            var steps = program.Sites;
            if (!program.GlobalIndex && steps.Select(site => site.Program).Distinct().Count() != 1)
                throw new InvalidDataException("Remote Maku requires unambiguous command indices.");
            // Native wait opcodes publish the continuation immediately, while
            // the managed interpreter holds its actual wait instruction.
            var waitCursors = new StringBuilder("# index\tcursor\n");
            for (int index = 0; index < steps.Count; index++)
            {
                var site = steps[index];
                if (site.Program != "remoteMakuCutsceneScript") continue;
                int next = site.Offset + site.Size;
                bool wait = site.Size == 1 && _rom[site.Offset] >= 0xf0;
                // Both collapsed palette handlers own an asm15 followed
                // immediately by checkpalettefadedone. The latter saves
                // its own opcode address while wPaletteThread_mode != 0.
                bool paletteWait = site.Host == Receiver.NativeBlock && _rom[next] == 0xd1;
                // resetmusic ($e4 $ff) and orroomflag ($b1) both yield
                // after consuming their operands. The interpreter is then
                // poised at the actual next command, not the preceding wait.
                bool postYield = index > 0 && steps[index - 1] is var prior &&
                    prior.Program == site.Program && prior.Offset + prior.Size == site.Offset &&
                    (prior.Host == Receiver.NativeYield && prior.Handler == "ResetMusic" &&
                        _rom[prior.Offset] == 0xe4 && _rom[prior.Offset + 1] == 0xff ||
                        _rom[prior.Offset] == 0xb1);
                if (!wait && !paletteWait && !postYield) continue;
                waitCursors.Append(index).Append('\t')
                    .Append((((postYield ? site.Offset : next) & BankMask) | 0x4000).ToString("x4")).Append('\n');
            }
            Table("cutscenes/" + table.Replace("_event", "_wait_cursors"), waitCursors.ToString());
            int music = _rom[steps[2].Offset + 1], lockByte = _rom[steps[4].Offset + 3], delay = _rom[steps[6].Offset + 3];
            int Wait(int step) => DelayFrames[_rom[steps[step].Offset] - 0xf0];
            var (normal, linked) = RemoteMakuText(steps.Single(x => x.Host == Receiver.RemoteMaku));

            int group = room[5] - '0', map = Convert.ToInt32(room.Substring(9, 2), 16);
            int afterTower = _symbols["blackTowerExplanationCutsceneHandler@cbb8_01@state6"];
            int afterMoblin = _symbols["kingMoblinDefeated_spawnInteraction8a"];
            (int Id, int Sub, int Parameter) FromPlacement(RoomPlacement p) => (p.Id, p.Sub, p.Parameter);
            var (id, sub, selector) = table switch
            {
                "remote_maku_wing_dungeon_event" => FromPlacement(_objectInstructions[_symbols["objectData7e69"]]),
                "remote_maku_seventh_essence_event" => FromPlacement(_objectInstructions[_symbols["objectData7798"] + 5]),
                "remote_maku_third_essence_event" => (_rom[afterTower + 29], _rom[afterTower + 32], _rom[afterTower + 35]),
                "remote_maku_moblin_event" => (_rom[afterMoblin + 5], 0, _rom[afterMoblin + 9]),
                _ => FromPlacement(_placements.Single(p => p.Label == room && p.Id == 0x8a))
            };
            int code = _symbols["interactionCode8a@checkConditionsAndSetText"];
            int check = Address(code / BankSize, Word(code + 4 + selector * 2));
            int essence = selector switch { 0 => 1, 1 or 2 or 6 => 0, _ => 1 << _rom[check + 1] };
            int treasure = selector == 2 ? _rom[check + 1] : byte.MaxValue;
            int flag = _rom[_symbols["interactionCode8a"] + 29];
            string row = $"{group}\t{map:x2}\t{id:x2}\t{sub:x2}\t{selector:x2}\t{essence:x2}\t{treasure:x2}\t{flag:x2}\t{normal:x4}\t{linked:x4}\t{normal & 255:x2}\t{linked & 255:x2}\t{music:x2}\t{lockByte:x2}\t{delay}\t{PaletteFadeDispatchFrames(delay, explicitCompletionCheck: true)}\t{Wait(3)}\t{Wait(8)}\t{Wait(9)}\t{Wait(11)}";
            Table("cutscenes/" + table, header + "\n" + row + "\t" + MakuConfetti(sub) + "\n");
        }
    }

    private string MakuConfetti(int subid)
    {
        bool past = subid == 1;
        int code = _symbols["makuConfetti_subid" + subid];
        int Local(int at) => Address(code / BankSize, Word(at));
        int init = Local(code + 4), spawn = Local(code + 6), update = Local(code + 8);
        int count = _rom[spawn + (past ? 35 : 34)];
        int delays = Local(spawn + (past ? 43 : 42));
        int positions = Local(init + (past ? 24 : 15)) + (past ? 0 : 6);
        string delayList = string.Join(',', _rom.AsSpan(delays, count + (past ? 0 : 1)).ToArray());
        var coords = new string[count];
        for (int i = 0; i < count; i++)
        {
            if (past)
            {
                int p = positions + i % _rom[init + 18] * 2;
                coords[i] = $"{_rom[p]}:{_rom[p + 1]}:0:0";
            }
            else
            {
                int p = positions + i * 6;
                coords[i] = $"{(sbyte)_rom[p]}:{_rom[p + 1]}:{Word(p + 2)}:{Word(p + 4)}";
            }
        }
        string common = $"{count}\t{delayList}\t{string.Join(',', coords)}";
        if (past)
        {
            int Component(int offset) => (short)(_rom[init + offset] | _rom[init + offset + 2] << 8);
            return $"{common}\t0\t0\t0\t{_rom[spawn + 6]}\t{_rom[spawn + 8]:x2}\t0\t0\t0\tpast\t{_rom[init + 12]}\t{Component(45)}\t{Component(52)}\t{Component(59)}";
        }
        return $"{common}\t{Word(Local(update + 24))}\t{_rom[init + 47]}\t{_rom[update + 19]}\t{_rom[update + 6]}\t{_rom[update + 8]:x2}\t{Word(update + 67)}\t{Word(update + 95)}\t{_rom[update + 44]}\tpresent\t{_rom[spawn + 24]}\t0\t0\t0";
    }
}
