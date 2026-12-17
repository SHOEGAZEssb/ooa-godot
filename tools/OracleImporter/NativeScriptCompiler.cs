using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private sealed record ScriptPosition(string Scope, int Address, string Macro, int Length);

    private static void BindScripts(string game, string folder, AssemblySourceRepository repository,
        Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        var maps = new Dictionary<string, Dictionary<int, ScriptPosition>>();
        string[] visibility = game == "ages" ? ["wMamamuDogLocation", "wDimitriState"] :
            ["conditionalHoronNPCLookupTable", "wRoomStateModifier", "wObtainedSeasons", "wIsLinkedGame", "zelda_state0@subid9"];
        foreach (string label in visibility)
            bindings.Addresses[label] = symbols[label] is int value ? value :
                throw new InvalidDataException($"Missing NPC visibility symbol {label}.");
        var definitions = new Dictionary<string, List<(string Source, int Line)>>();
        int mainBank = game == "ages" ? 0x0c : 0x0b;
        foreach (string path in new[] { "common/commonScripts", $"{game}/dungeonScripts", $"{game}/scripts",
            $"{game}/scripts2", $"{game}/scriptHelper" })
        {
            string relative = "scripts/" + path + ".s";
            if (!File.Exists(Path.Combine(repository.Root, relative))) continue;
            var map = maps[path] = [];
            int bank = path.EndsWith("/scriptHelper") || path.EndsWith("/scripts2") ? mainBank + 9 : mainBank;
            int cursor = -1;
            foreach (var node in repository.Open(relative).Nodes)
            {
                if (!node.IsActive) continue;
                int line = node.Span.Start.Line;
                if (node.Kind == AssemblyNodeKind.Label)
                {
                    string label = node.Name.StartsWith('@') ? node.EnclosingGlobalLabel + node.Name : node.Name;
                    if (!definitions.TryGetValue(label, out var locations)) definitions[label] = locations = [];
                    locations.Add((path, line));
                    if (symbols[$"bank:{bank:x2}:{label}"] is int physical) cursor = physical;
                    else if (symbols[label] is int any) cursor = any;
                    continue;
                }
                if (cursor < 0) continue;
                if (node.Kind == AssemblyNodeKind.Data)
                {
                    cursor += (node.Name == ".dw" ? 2 : 1) * node.Operands.Count;
                    continue;
                }
                if (node.Kind != AssemblyNodeKind.MacroInvocation) continue;
                int size = ScriptLength(node, rom, cursor);
                if (size == 0) { cursor = -1; continue; }
                map[line] = new ScriptPosition(node.EnclosingGlobalLabel ?? "", cursor, node.Name, size);
                cursor += size;
            }
        }
        BindSceneTables(game, folder, symbols, bindings, maps);
        BindNpcDispatch(game, folder, symbols, bindings, rom);
        var text = NativeRomAssets.ScriptMessages(rom, game == "ages", bindings);
        if (game == "ages")
        {
            const string script = "genericNpcScript";
            var generic = new List<ScriptSite>();
            foreach (var (line, command) in maps["common/commonScripts"].Where(entry => entry.Value.Scope == script))
            {
                string actor = command.Macro is "checkabutton" or "initcollisions" ? "Self" : "";
                generic.Add(new ScriptSite(script, generic.Count == 0 ? script : "--", line,
                    command.Address, command.Length, actor, Receiver.Default, "", 0, MessageStyle.None, null));
            }
            const string run = "scriptCmd_runGenericNpc";
            int entry = repository.Open("code/scripting.s").Nodes.First(node => node.Name == run).Span.Start.Line;
            generic.Add(new ScriptSite(script, run, entry, (int)symbols[run]!, 16, "Self",
                Receiver.EnterNpc, "", 0, MessageStyle.None, null));
            bindings.Scripts.Add(new("common/cutscenes/generic_npc_commands.tsv", false, false, generic));
        }
        foreach (string file in Directory.EnumerateFiles(folder, "*.tsv", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using var input = File.OpenText(file);
            string header = input.ReadLine() ?? "";
            if (!header.StartsWith("# script", StringComparison.Ordinal) || !header.Contains("payload-base64")) continue;
            string relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
            if (relative == "cutscenes/nayru_intro_commands.tsv")
            {
                bindings.Scripts.Add(NayruIntro(input, relative, maps, symbols));
                continue;
            }
            var sources = new Dictionary<string, string>();
            var sites = new List<ScriptSite>();
            int failures = 0;
            bool global = false;
            string previous = "";
            while (input.ReadLine() is string line)
            {
                string[] cells = line.Split('\t');
                string name = cells[0];
                int number = int.Parse(cells[3], CultureInfo.InvariantCulture);
                int index = int.Parse(cells[2], CultureInfo.InvariantCulture);
                if (previous != name && index != 0) global = true;
                previous = name;
                if (!sources.TryGetValue(name, out string? source))
                {
                    if (!definitions.TryGetValue(name.Split(':')[0], out var candidates))
                        definitions.TryGetValue(cells[1], out candidates);
                    source = candidates?.MinBy(site => Math.Abs(site.Line - number)).Source ?? "";
                    sources[name] = source;
                }
                if (game == "seasons" && cells[1].StartsWith("node") && int.TryParse(cells[1].AsSpan(4), out int node))
                {
                    if (node < 660) source = "common/commonScripts";
                    else if (node >= 6488) source = game + "/scripts2";
                }
                else if (char.IsAsciiLetter(cells[1].FirstOrDefault()) && definitions.TryGetValue(cells[1], out var matching))
                    source = matching.MinBy(site => Math.Abs(site.Line - number)).Source;
                var map = maps.GetValueOrDefault(source);
                var pos = map?.GetValueOrDefault(number);
                if (pos == null && name == "dinScript_discoverLinkCollapsed_body")
                    pos = maps["seasons/scripts"].GetValueOrDefault(number);
                if (map != null && definitions.TryGetValue(name, out var starts) &&
                    starts.Any(pair => pair.Source == source && pair.Line == number))
                    pos = LabelCommand(map, name, index);
                if (name is "stubScript" or "unsupported-subid" && cells[4] == "nativeyield")
                    pos = new ScriptPosition(name, (int)symbols["stubScript"]!, "scriptend", 1);
                if (name == "interaction6b_subid00")
                {
                    sites.Add(new ScriptSite(name, cells[1], number, (int)symbols["interaction6b_subid00@substate0"]!,
                        52, "", Receiver.ImpaHelp, "", 0, MessageStyle.WithoutPosition, null));
                    continue;
                }
                if (name == "mayorsScript" && cells[4] == "scriptjump" && pos?.Macro == "scriptend")
                    pos = map!.Values.First(site => site.Scope == name && site.Macro == "scriptjump" && site.Address > pos.Address);
                ScriptSite? site = pos == null ? null : BindSite(cells, pos, number, rom, bindings, text);
                if (site?.Host == Receiver.RemoteMaku)
                {
                    int start = (int)symbols["interactionCode8a@val00"]!;
                    int end = (int)symbols["interactionCode8a@val0b"]!;
                    int pointer = Array.FindIndex(rom, start, end - start, v => v == (byte)site.Group);
                    if (pointer < 0 || rom[pointer - 1] != 1) site = null;
                    else site = site with { Group = pointer };
                }
                if (site?.Host == Receiver.HarpSong) site = site with { Group = (int)symbols["interactionCodec5"]! };
                if (site?.Host == Receiver.GenericText)
                    site = site with { Group = sites.First(s => s.Host == Receiver.Default && rom[s.Offset] == 0x98).Offset };
                if (site == null)
                {
                    Console.Error.WriteLine($"Unsupported script binding {relative}:{number} at {pos?.Address:x} ({cells[4]}).");
                    failures++;
                }
                else sites.Add(site);
            }
            if (failures != 0) throw new InvalidDataException($"Missing {failures} script bindings in {relative}.");
            bindings.Scripts.Add(new(relative, header.Contains("`t"), global, sites));
        }
    }

    private static ScriptPosition? LabelCommand(Dictionary<int, ScriptPosition> map, string name, int index)
    {
        var commands = map.Values.Where(x => x.Scope == name);
        // the rescue converters label every step with the entry line. Inline shared tails
        // and omit preconditions already resolved when the host activates the sequence.
        commands = name switch
        {
            "moblin_subid00Script" or "moblin_subid01Script" =>
                commands.Where(x => x.Macro != "scriptjump").Concat(map.Values.Where(x => x.Scope == "moblin_jumpUntilLinkApproaches")),
            "makuSprout_subid01Script" => commands.Skip(1),
            "interaction6b_subid04Script" => commands.Where(x => x.Macro != "setcollisionradii" &&
                !(x.Macro == "asm15" && map.Values.Any(y => y.Address == x.Address + x.Length && y.Macro == "jumpifmemoryset"))),
            _ => commands
        };
        return commands.ElementAtOrDefault(index);
    }

    private static int ScriptLength(AssemblyNode node, byte[] rom, int at)
    {
        switch (node.Name)
        {
            case "wait":
                if (!int.TryParse(node.Operands[0], out int time)) return rom[at] == 0xd7 ? 2 : 1;
                int cursor = at;
                do
                {
                    int op = rom[cursor++];
                    if (op == 0xd7) time -= rom[cursor++];
                    else if (op is >= 0xf0 and <= 0xfc) time -= NativeRomAssets.DelayFrames[op - 0xf0];
                    else return 0;
                } while (time > 0);
                return cursor - at;
            case "scriptjump" or "jump2byte" or "setstate" or "incstate" or "setsubstate" or "generatesecret" or
                "askforsecret" or "setangle" or "setspeed" or "setanimation" or "setanimationfromangle" or "cplinkx" or
                "setangleandanimation" or "rungenericnpclowindex" or "showtextlowindex" or "showtextnonexitablelowindex" or
                "orroomflag" or "setglobalflag" or "unsetglobalflag" or "jumptable_objectbyte" or "setcounter1" or "playsound" or
                "setmusic" or "resetmusic" or "setdisabledobjects" or "settilehere" or "shakescreen" or "moveup" or
                "moveright" or "movedown" or "moveleft":
                return 2;
            case "jumptable_memoryaddress" or "setcoords" or "setcollisionradii" or "writeobjectbyte" or
                "setanimationfromobjectbyte" or "getrandombits" or "addobjectbyte" or "setzspeed" or "rungenericnpc" or
                "showtext" or "showtextnonexitable" or "settextid" or "writec6xx" or "callscript" or "jumpifnoenemies" or
                "checkobjectbyteeq" or "spawnitem" or "giveitem" or "spawnenemyhere" or "settileat" or "maketorcheslightable" or
                "createpuffnodelay":
                return 3;
            case "loadscript" or "writememory" or "ormemory" or "showtextdifferentforlinked" or "jumpifroomflagset" or
                "jumpifglobalflagset" or "jumpiftextoptioneq" or "jumpiftradeitemeq" or "checkflagset" or "checkmemoryeq" or
                "jumpifitemobtained" or "checktile":
                return 4;
            case "spawninteraction" or "spawnenemy" or "jumpifc6xxset" or "jumprandom" or "jumpiflinkvariableneq" or "jumpifobjectbyteeq":
                return 5;
            case "jumpifmemoryset" or "jumpifmemoryeq" or "writeobjectword": return 6;
            case "applyspeed": return node.Operands.Count == 0 ? 1 : 2;
            case "asm15": return node.Operands.Count == 1 ? 3 : 4;
            case "scriptend" or "turntofacelink" or "checktext" or "makeabuttonsensitive" or "showloadedtext" or
                "checkabutton" or "checkcfc0bit" or "xorcfc0bit" or "setdisabledobjectsto91" or "enableallobjects" or
                "setdisabledobjectsto11" or "disablemenu" or "enablemenu" or "disableinput" or "enableinput" or "retscript" or
                "stopifitemflagset" or "stopifroomflag40set" or "stopifroomflag80set" or "checkcollidedwithlink_onground" or
                "checkpalettefadedone" or "checknoenemies" or "checknotcollidedwithlink_ignorez" or "checkheartdisplayupdated" or
                "checkrupeedisplayupdated" or "checkcollidedwithlink_ignorez" or "createpuff" or "updatelinkrespawnposition" or
                "initcollisions" or "delay":
                return 1;
            default: return 0;
        }
    }

}
