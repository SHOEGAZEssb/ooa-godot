using System.Collections;
using System.Text;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // the port interleaves independently running actors in one timeline. Each range
    // maps the first host step to the corresponding span of the actor's script.
    private static ScriptTable NayruIntro(TextReader input, string path,
        Dictionary<string, Dictionary<int, ScriptPosition>> maps, Hashtable symbols)
    {
        var main = maps["ages/scripts"];
        var helper = maps["ages/scriptHelper"];
        var positions = new Dictionary<int, (ScriptPosition Code, int Speed)>();
        void Range(int step, int first, int last, bool bank15 = false)
        {
            var commands = bank15 ? helper : main;
            int speed = 0;
            foreach (var (line, command) in commands)
            {
                if (line > last) break;
                if (command.Macro == "setspeed") speed = command.Address;
                if (line < first || command.Macro is "setspeed" or "setangle") continue;
                positions.Add(step++, (command, speed));
            }
        }

        // Ralph and Nayru synchronize with the controller and Impa via cfd0.
        Range(2, 1985, 1989);
        Range(8, 1733, 1733);
        Range(9, 1737, 1743);
        Range(14, 1994, 1999);
        Range(19, 1748, 1748);
        Range(20, 1747, 1747);
        Range(21, 1750, 1751);
        Range(23, 987, 987);
        Range(24, 989, 1003);
        Range(36, 1004, 1018);

        // ghost motion repeats one speed-controlled block per change of heading.
        Range(49, 1924, 1924, true);
        Range(50, 1926, 1926, true);
        for (int i = 0; i < 6; i++)
        {
            int line = 1931 + i * 11;
            Range(51 + i * 3, line, line + 1, true);
            Range(53 + i * 3, line + 9, line + 9, true);
        }
        Range(69, 1996, 1996, true);
        Range(72, 8888, 8893);
        Range(81, 1997, 2014, true);
        Range(90, 2021, 2022, true);
        Range(92, 2026, 2026, true);
        Range(94, 2027, 2027, true);
        Range(99, 2029, 2050);
        Range(113, 2054, 2060);
        Range(122, 3160, 3160);
        Range(124, 2067, 2073);
        Range(128, 1791, 1797);
        Range(132, 1799, 1799);
        Range(133, 1800, 1800);
        Range(134, 1802, 1802);

        // the aftermath uses scriptHelp's Ralph and the unlinked gift branch.
        Range(155, 1420, 1470, true);
        Range(185, 1472, 1472, true);
        Range(187, 1024, 1024);
        Range(188, 1026, 1044);
        Range(207, 1045, 1045);
        Range(208, 1048, 1048);
        Range(211, 1054, 1065);
        Range(222, 1068, 1068);

        int Symbol(string name) => (int)symbols[name]!;
        int State(string state) => Symbol("nayruSingingCutsceneHandler@state" + state);
        var sites = new List<ScriptSite>();
        while (input.ReadLine() is string line)
        {
            string[] cells = line.Split('\t');
            int step = sites.Count;
            string callback = Encoding.UTF8.GetString(Convert.FromBase64String(cells[8])).Split('\0')[0];
            var (script, speed) = positions.GetValueOrDefault(step);
            int address = step switch
            {
                48 => Symbol("runVeranGhostSubid0@substate0"),
                50 => Symbol("linkCutscene3@substate4"),
                70 or 71 or 78 or 79 => Symbol("runVeranGhostSubid0@substate2"),
                97 => State("7"),
                135 => State("A"),
                137 or 138 or 139 => State("B"),
                186 => Symbol("linkCutscene4@substate1"),
                209 => Symbol("treasureObjectData05"),
                _ => script?.Address ?? State(step switch
                {
                    < 45 => "3", < 49 => "4", < 93 => "5", < 97 => "6", < 117 => "7",
                    < 119 => "8", < 134 => "9", < 141 => "C", _ => "D"
                })
            };
            var receiver = cells[4] switch
            {
                "nativeyield" => Receiver.NativeYield,
                "nativeblock" => Receiver.IntroBlock,
                _ => Receiver.Intro
            };
            int length = script?.Length ?? 1;
            if (callback == "VeranReaction") speed = script!.Address;
            if (receiver == Receiver.IntroBlock && callback == "ParallelObjectMovement") speed = main[1760].Address;
            if (receiver == Receiver.IntroBlock && callback == "ObjectMovement" && script!.Macro == "applyspeed")
            {
                var instructions = address / 0x4000 == 0x15 ? helper : main;
                int angle = instructions.Values.Last(x => x.Address < address && x.Macro == "setangle").Address;
                length += address - angle;
                address = angle;
            }
            sites.Add(new ScriptSite(cells[0], cells[1], int.Parse(cells[3]), address, length,
                cells[5], receiver, callback, receiver == Receiver.IntroBlock ? speed : 0, MessageStyle.None, null));
        }
        return new ScriptTable(path, true, true, sites);
    }
}
