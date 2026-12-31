using System.Collections;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private sealed record ScriptPosition(string Scope, int Address, string Macro, int Length,
        string Label, IReadOnlyList<string> Operands, int EntryLine);

    private static void BindScripts(string game, string folder, AssemblySourceRepository repository,
        Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        var maps = new Dictionary<string, Dictionary<int, ScriptPosition>>();
        string[] visibility = game == "ages" ? ["wMamamuDogLocation", "wDimitriState"] :
            ["conditionalHoronNPCLookupTable", "wRoomStateModifier", "wObtainedSeasons", "wIsLinkedGame", "zelda_state0@subid9"];
        foreach (string label in visibility)
            bindings.Addresses[label] = symbols[label] is int value ? value :
                throw new InvalidDataException($"Missing NPC visibility symbol {label}.");
        string rules = Path.GetFullPath(Path.Combine(folder, "..", "Scripts"));
        int mainBank = game == "ages" ? 0x0c : 0x0b;
        foreach (string path in new[] { "common/commonScripts", $"{game}/dungeonScripts", $"{game}/scripts",
            $"{game}/scripts2", $"{game}/scriptHelper" })
        {
            string relative = "scripts/" + path + ".s";
            if (!File.Exists(Path.Combine(repository.Root, relative))) continue;
            var map = maps[path] = [];
            int bank = path.EndsWith("/scriptHelper") || path.EndsWith("/scripts2") ? mainBank + 9 : mainBank;
            int cursor = -1, entryLine = -1;
            string previousLabel = "";
            foreach (var node in repository.Open(relative).Nodes)
            {
                if (!node.IsActive) continue;
                int line = node.Span.Start.Line;
                if (node.Kind == AssemblyNodeKind.Label)
                {
                    string label = node.Name.StartsWith('@') ? node.EnclosingGlobalLabel + node.Name : node.Name;
                    previousLabel = node.Name;
                    if (char.IsAsciiLetter(previousLabel.FirstOrDefault())) entryLine = line;
                    if (symbols[$"bank:{bank:x2}:{label}"] is int physical) cursor = physical;
                    else if (symbols[label] is int any) cursor = any;
                    continue;
                }
                if (cursor < 0) continue;
                if (node.Kind == AssemblyNodeKind.Data)
                {
                    // seasons emits $86,$08 literally because generatesecret requires an operand >= $30.
                    if (path == "seasons/scripts" && node.EnclosingGlobalLabel == "goronScript_giveSubrosianSecret")
                    {
                        if (node.Name != ".db" || node.Operands is not ["$86", "$08"] ||
                            rom[cursor] != 0x86 || rom[cursor + 1] != 0x08)
                            throw new InvalidDataException($"{relative}:{line}: expected raw generatesecret $86,$08.");
                        map[line] = new ScriptPosition(node.EnclosingGlobalLabel, cursor, "generatesecret",
                            node.Operands.Count, previousLabel, [node.Operands[1]], entryLine);
                    }
                    cursor += (node.Name == ".dw" ? 2 : 1) * node.Operands.Count;
                    continue;
                }
                if (node.Kind != AssemblyNodeKind.MacroInvocation) continue;
                int size = ScriptLength(node, rom, cursor);
                if (size == 0) { cursor = -1; continue; }
                map[line] = new ScriptPosition(node.EnclosingGlobalLabel ?? "", cursor, node.Name, size,
                    previousLabel, node.Operands, entryLine);
                cursor += size;
            }
        }
        // Preserve the actual common script entry for both game ROMs.
        bindings.Addresses["genericNpcScript"] = symbols["genericNpcScript"] is int genericEntry
            ? genericEntry : throw new InvalidDataException($"Missing {game} genericNpcScript.");
        BindSceneTables(game, rules, symbols, bindings, maps, rom);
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
        BindPrograms(game, rules, maps, symbols, bindings, rom);
        BindNpcDispatch(game, rules, symbols, bindings, rom);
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
