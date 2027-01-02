using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private static int PaletteFadeDispatchFrames(int delay, bool explicitCompletionCheck) =>
        1 + delay * 32 + (explicitCompletionCheck ? 1 : 0);

    private void ReadScripts()
    {
        Table("objects/npc_visibility", new NpcVisibility(this).Read());
        ReadSceneTables();
        ReadNpcDispatch();
        ReadPuzzleScriptBindings();
        // genericNpcScript is four native commands (the synthetic transfer
        // command has no PC in this script). Validate actual original bytes
        // and jump target independently for each ROM before exposing cursors.
        int generic = _symbols["genericNpcScript"];
        int entry = (generic & BankMask) | 0x4000;
        if (_rom[generic] != 0xeb || _rom[generic + 1] != 0x9e || _rom[generic + 2] != 0x9d ||
            BigWord(generic + 3) != entry + 1)
            throw new InvalidDataException($"{_game} original generic NPC script opcode or loop target differs.");
        var genericRows = new StringBuilder("# index\tcursor\n");
        for (int i = 0; i < 4; i++)
            genericRows.Append(i).Append('\t').Append((entry + i).ToString("x4")).Append('\n');
        Table("metadata/generic_npc_script_cursors", genericRows.ToString());
        if (_ages)
        {
            // The original female-villager state-zero table selects a real
            // $97 command, then its first state-one visit transfers to the
            // generic interpreter. Retain the selected source text and PC.
            var entries = new SortedDictionary<(int Subid, int Text), int>();
            foreach (var (first, last, name, count) in new[] {
                (1, 2, "subid1And2ScriptTable", 6),
                (3, 4, "subid3And4ScriptTable", 8),
                (5, 5, "subid5ScriptTable", 8) })
            {
                int table = _symbols["interactionCode3b@" + name];
                for (int i = 0; i < count; i++)
                {
                    int cursor = Word(table + i * 2);
                    int command = Address(generic / BankSize, cursor);
                    if (_rom[command] != 0x97)
                        throw new InvalidDataException($"Female villager source {name} row {i} is not rungenericnpc.");
                    int text = BigWord(command + 1);
                    for (int subid = first; subid <= last; subid++)
                    {
                        var key = (subid, text);
                        if (entries.TryGetValue(key, out int prior) && prior != cursor)
                            throw new InvalidDataException($"Ambiguous female villager source {subid:x2}/TX_{text:x4}.");
                        entries[key] = cursor;
                    }
                }
            }
            var transferRows = new StringBuilder("# subid\ttext_id\tcursor\n");
            foreach (var (key, cursor) in entries)
                transferRows.Append($"{key.Subid:x2}\t{key.Text:x4}\t{cursor:x4}\n");
            Table("metadata/female_villager_transfer_cursors", transferRows.ToString());
        }
        // Enemy shutter scripts are compiled from the original command graph
        // in each ROM. The actual interpreter index identifies the native PC.
        var shutter = _symbols.Scripts.Single(s => s.Path == "cutscenes/enemy_shutter_commands.tsv");
        if (!shutter.GlobalIndex || shutter.Sites.Select(s => s.Offset).Distinct().Count() != shutter.Sites.Count ||
            shutter.Sites.Select(s => s.Offset / BankSize).Distinct().Count() != 1)
            throw new InvalidDataException("Enemy shutter commands must have distinct native addresses in one bank.");
        var shutterRows = new StringBuilder("# index\tcursor\n");
        for (int i = 0; i < shutter.Sites.Count; i++)
            shutterRows.Append(i).Append('\t').Append(((shutter.Sites[i].Offset & BankMask) | 0x4000).ToString("x4")).Append('\n');
        Table("cutscenes/enemy_shutter_script_cursors", shutterRows.ToString());
        // Tingle uses the same interpreter but publishes the source PC in
        // its physical allocation. Keep the decoded ROM addresses with the
        // generated command graph; the runtime never guesses script offsets.
        if (_symbols.Scripts.SingleOrDefault(s => s.Path == "cutscenes/tingle_commands.tsv") is { } tingle)
        {
            if (tingle.Sites.Select(s => s.Offset).Distinct().Count() != tingle.Sites.Count ||
                tingle.Sites.Select(s => s.Offset / BankSize).Distinct().Count() != 1)
                throw new InvalidDataException("Tingle commands must have distinct native addresses in one bank.");
            var rows = new StringBuilder("# index\tcursor\n");
            for (int i = 0; i < tingle.Sites.Count; i++)
                rows.Append(i).Append('\t').Append(((tingle.Sites[i].Offset & BankMask) | 0x4000).ToString("x4")).Append('\n');
            Table("cutscenes/tingle_script_cursors", rows.ToString());
        }
        foreach (var table in _symbols.Scripts)
        {
            _token.ThrowIfCancellationRequested();
            byte[] data = Encoding.UTF8.GetBytes(RenderScript(table));
            if (table.Path.StartsWith("common/", StringComparison.Ordinal)) _files.Add(table.Path, data);
            else Add(table.Path, data);
        }
    }

    private string RenderScript(ScriptTable table)
    {
        const string header = "# script\tlabel\tindex\tsource-line\topcode\tactor\targ0\targ1\tpayload-base64";
        var result = new StringBuilder(table.Escaped ? header.Replace("\t", "`t") : header).Append('\n');
        var labels = new Dictionary<(string Scope, int Pointer), int>();
        var local = new Dictionary<(string Scope, int Pointer), int>();
        var next = new Dictionary<string, int>(StringComparer.Ordinal);
        string Scope(ScriptSite site) => table.GlobalIndex ? "" : site.Program;
        foreach (var site in table.Sites)
        {
            string scope = Scope(site);
            int i = next.GetValueOrDefault(scope);
            labels.TryAdd((scope, site.Offset & BankMask), i);
            local.TryAdd((site.Program, site.Offset & BankMask), i);
            next[scope] = i + 1;
        }
        var ends = next;
        var lastOpcode = table.Sites.GroupBy(Scope).ToDictionary(group => group.Key, group => _rom[group.Last().Offset]);
        next = new(StringComparer.Ordinal);
        foreach (var site in table.Sites)
        {
            string scope = Scope(site);
            int index = next.GetValueOrDefault(scope);
            next[scope] = index + 1;
            int at = site.Offset;
            int op = _rom[at], a = _rom[at + 1], b = _rom[at + 2], c = _rom[at + 3];
            string handler = site.Handler;
            string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
            string Target(int pointer) => local.TryGetValue((site.Program, pointer & BankMask), out int value) ||
                labels.TryGetValue((scope, pointer & BankMask), out value)
                ? Number(value) : throw new InvalidDataException($"Unknown {site.Program} target {pointer:x4} at {at:x}.");
            void Row(string opcode, string arg0 = "", string arg1 = "", string payload = "")
            {
                result.Append($"{site.Program}\t{site.Label}\t{index}\t{site.Line}\t{opcode}\t{site.Actor}\t{arg0}\t{arg1}\t{Base64(payload)}\n");
            }
            string animation = site.Animation is NativeAnimation anim ? RenderAnimation(anim) :
                site.Style == MessageStyle.Native ? "native" : site.Style == MessageStyle.Key
                    ? Number(op is >= 0xec and <= 0xef ? op - 0xec : a) : "";
            string A = a.ToString("x2"), B = b.ToString("x2"), C = c.ToString("x2");
            int Helper(int pc) => Address(0x15, Word(pc + 1));
            switch (site.Host)
            {
                case Receiver.Intro:
                case Receiver.IntroBlock:
                    var (operation, param, body) = IntroCommand(site);
                    Row(operation, param, payload: body);
                    continue;
                case Receiver.ImpaHelp:
                    int help = Word(at + 18);
                    switch (index)
                    {
                        case 0: Row("disablemenu"); break;
                        case 1: Row("setdisabledobjectscontinue", _rom[at + 5].ToString("x2")); break;
                        case 2: Row("setcounter", Number(_rom[at + 15])); break;
                        case 3: Row("showtext", help.ToString("x4"), payload: ScriptText(help, site.Style)); break;
                        case 4: Row("waitpreloadedcounter"); break;
                        case 5: Row("setdisabledobjectscontinue", "00"); break;
                        case 6: Row("native", payload: "installHelpSimulatedInput"); break;
                        case 7: Row("orroomflagcontinue", (1 << ((_rom[at + 48] >> 3) & 7)).ToString("x2")); break;
                        case 8: Row("scriptend"); break;
                        default: throw new InvalidDataException("Unknown Impa help state.");
                    }
                    continue;
                case Receiver.HarpSong:
                    // states 1 through 5 share one musical phrase, bounded by two dispatch frames.
                    int states = site.Group + 4;
                    int state0 = Address(site.Group / BankSize, Word(states));
                    int state1 = Address(site.Group / BankSize, Word(states + 2));
                    Row("nativeblock", Number(2 + _rom[state0 + 12] + 4 * _rom[state1 + 5]), payload: handler);
                    continue;
                case Receiver.Jump:
                    int routine = Address(at / BankSize, Word(at + 1));
                    int jump = Helper(routine), gravity = Helper(routine + 3);
                    Row("jump", Number((short)(_rom[jump + 4] | _rom[jump + 7] << 8)),
                        _rom[gravity + 1].ToString("x2"), _rom[jump + 9].ToString("x2"));
                    continue;
                case Receiver.RemoteMaku:
                    var (text, extra) = RemoteMakuText(site);
                    Row("showtextdifferentforlinkedcontinue", text.ToString("x4"), extra.ToString("x4"),
                        ScriptText(text, site.Style) + "\0" + ScriptText(extra, site.Style));
                    continue;
                case Receiver.Flicker:
                    int flicker = Helper(at);
                    int field = _rom[flicker] == 6 ? _rom[flicker + 7] : _rom[flicker + 2];
                    int shifts = _rom[flicker] == 6 ? _rom[flicker + 1] : 2;
                    Row("flicker", (handler == "NativeField" ? field : field & 63).ToString("x2"), shifts.ToString("x2"));
                    continue;
                case Receiver.LocalAnimation:
                    Row("setanimationcontinue", _rom[Helper(at) + 1].ToString("x2"), payload: animation);
                    continue;
                case Receiver.TradeChoice:
                    Row("jumptablememory", payload: $"{handler}|{index + 1},{index + 2},{index + 3}");
                    continue;
                case Receiver.TradeJump:
                    Row("scriptjumpyield", labels[(scope, at & BankMask)] == index - 1 ? Number(index + 2) : Target(Word(at + 2)));
                    continue;
                case Receiver.GenericText:
                    int previousId = BigWord(site.Group + 1);
                    Row("showtext", previousId.ToString("x4"), payload: ScriptText(previousId, site.Style));
                    continue;
                case Receiver.Native:
                case Receiver.NativeYield:
                case Receiver.Gate:
                case Receiver.GateContinue:
                    Row(site.Host switch
                    {
                        Receiver.Native => "native", Receiver.NativeYield => "nativeyield",
                        Receiver.Gate => "gate", _ => "gatecontinue"
                    }, payload: ScriptBinding(handler, at));
                    continue;
                case Receiver.EnterNpc: Row("entergenericnpc"); continue;
                case Receiver.SetAngle: Row("setangle", op == 0x8e ? B : A); continue;
                case Receiver.AngleAndAnimation:
                    if (op != 0x96) throw new InvalidDataException($"Expected setangleandanimation at {at:x}.");
                    Row("setangleandanimation", A, payload: animation);
                    continue;
                case Receiver.State: Row("writeobjectbyte", "44", A); continue;
                case Receiver.RelativeField: Row("writeobjectbyte", (a & 63).ToString("x2"), B); continue;
                case Receiver.PreviousField: Row("writeobjectbyte", (a - 1).ToString("x2"), B); continue;
                case Receiver.NativeAnimation: Row("setanimationcontinue", C, payload: animation); continue;
                case Receiver.PlaySound: Row("playsound", C); continue;
                case Receiver.PlaySoundContinue: Row("playsoundcontinue", C); continue;
                case Receiver.GlobalFlag: Row("setglobalflag", op == 0xe0 ? _rom[Helper(at) + 1].ToString("x2") : C); continue;
                case Receiver.Entry: Row("scriptjump", "0"); continue;
                case Receiver.End: Row("scriptend"); continue;
                case Receiver.DisabledContinue: Row("setdisabledobjectscontinue", "00"); continue;
                case Receiver.NativeBlock: Row("nativeblock", Number(op switch
                    {
                        // asm15 starts the palette thread; the subsequent explicit
                        // checkpalettefadedone dispatch yields on the completed visit.
                        0xe1 => PaletteFadeDispatchFrames(c, _rom[at + 4] == 0xd1), 0x8c or >= 0xec and <= 0xef => a, _ => 1
                    }), payload: handler); continue;
                case Receiver.GenericInit: Row("initcollisions"); continue;
                case Receiver.GenericCheck: Row("checkabutton"); continue;
                case Receiver.GenericLoaded: Row("showloadedtext"); continue;
                case Receiver.GenericLoop: Row("scriptjump", Number(index - 2)); continue;
                case Receiver.External: Row("scriptjump", Number(table.Sites.FindIndex(x => x.Program == "genericNpcScript"))); continue;
                case Receiver.Predicate: Row("checkmemoryeq", handler.EndsWith("Mounted", StringComparison.Ordinal) || handler == "PlayerMoveComplete" ? "01" : "00", payload: handler); continue;
                case Receiver.SpecialWrite: Row("writememory", op == 0x9c ? Word(at + 1).ToString("x4") :
                    op == 0xe0 ? "01" : (1 << (op & 7)).ToString("x2"), payload: handler); continue;
                case Receiver.SetAnimation: Row("setanimation", (a / 8).ToString("x2"), payload: animation); continue;
                case Receiver.JumpTable:
                case Receiver.JumpTableYield:
                    if (op == 0xdf)
                    {
                        Row("jumptablememoryyield", payload: $"{handler}|{index + 1},{Target(Word(at + 2))}");
                        continue;
                    }
                    var choices = new StringBuilder(handler).Append('|');
                    int start = at + (op == 0x87 ? 3 : op == 0xc6 ? 2 : 1);
                    for (int i = 0; i < site.Group; i++)
                    {
                        if (i != 0) choices.Append(',');
                        choices.Append(Target(Word(start + i * sizeof(ushort))));
                    }
                    Row(site.Host == Receiver.JumpTable ? "jumptablememory" : "jumptablememoryyield", payload: choices.ToString());
                    continue;
            }

            switch (op)
            {
                case 0: Row("scriptend"); break;
                case >= 0x40 and < 0x80:
                case 0x83:
                    Row(site.Host == Receiver.BranchYield ? "scriptjumpyield" : "scriptjump",
                        Target(op == 0x83 ? Word(at + 2) : BigWord(at)));
                    break;
                case 0x88: Row("setcoords", A, B); break;
                case 0x89: Row("setangle", A); break;
                case 0x8b: Row("setspeed", A); break;
                case 0x8c: Row("applyspeed", A); break;
                case 0x8d: Row("setcollisionradii", A, B); break;
                case 0x8e: Row("writeobjectbyte", A, B); break;
                case 0x8f: Row("setanimation", A, payload: animation); break;
                case 0x91 or 0x92: Row("writememory", C, payload: ScriptBinding(handler, at)); break;
                case 0x93: Row("getrandombits", A, B); break;
                case 0x94: Row("addobjectbyte", A, B); break;
                case 0x96: Row("setanimationcontinue", (a / 8).ToString("x2"), payload: animation); break;
                case 0x97 or 0x98 or 0x9a or 0x9c or 0x9f:
                {
                    int id = op == 0x9c ? Word(at + 1) : site.Size == 2 ? (site.Group << 8) | a : BigWord(at + 1);
                    if (handler == "highOnly") id = a << 8;
                    string body = ScriptText(handler == "keeper" ? 0x2500 : id, site.Style);
                    if (op == 0x9f)
                    {
                        int linked = (a << 8) | c;
                        Row("showtextdifferentforlinked", id.ToString("x4"), linked.ToString("x4"),
                            body + "\0" + ScriptText(linked, site.Style));
                    }
                    else
                    {
                        string pos = handler == "pos" ? Regex.Match(Dialogue(id), @"\\pos\((\d)\)").Groups[1].Value : "";
                        if (handler == "pos" && pos == "" && site.Program.StartsWith("farore", StringComparison.Ordinal)) pos = "2";
                        Row(op is 0x9c or 0x97 && site.Host != Receiver.GenericTalk ? "settextid" : "showtext", id.ToString("x4"), pos, body);
                    }
                    break;
                }
                case 0x99: Row("checktext"); break;
                case 0x9b: Row("makeabuttonsensitive"); break;
                case 0x9d: Row("showloadedtext"); break;
                case 0x9e: Row("checkabutton"); break;
                case >= 0xa0 and <= 0xa7: Row("checkmemoryeq", "01", payload: handler); break;
                case 0xb0 or 0xc3 or 0xc8:
                    Row(op == 0xb0 ? "jumpifroomflagset" : op == 0xc3 ? "jumpiftextoptioneq" : "jumpiftradeitemeq",
                        op == 0xc8 ? (a - 1).ToString("x2") : A, Target(Word(at + 2)));
                    break;
                case 0xb1: Row("orroomflag", A); break;
                case 0xb6: Row("setglobalflag", A); break;
                case 0xb8 or 0xb9 or 0xba: Row("setdisabledobjects", op == 0xb8 ? "91" : op == 0xba ? "11" : "00"); break;
                case 0xbb: Row("disablemenu"); break;
                case 0xbc: Row("enablemenu"); break;
                case 0xbd: Row("disableinput"); break;
                case 0xbe: Row("enableinput"); break;
                case 0xc0: Row("callscript", Target(Word(at + 1))); break;
                case 0xc1: Row("return"); break;
                case 0xc9: // jumpIfNoEnemies: both outcomes yield.
                    Row("jumpifmemoryeqyield", "00", Target(Word(at + 1)), ScriptBinding(handler, at));
                    break;
                case 0xcc when site.Actor.Length != 0 && handler.Length == 0:
                    Row("jumpifobjectbyteeq", A, B, Target(Word(at + 3))); break;
                case 0xb3 or 0xb5 or 0xc7 or 0xcb or 0xcc or 0xdf:
                    Row(site.Host == Receiver.YieldOnMiss ? "jumpifmemoryeqyieldonmiss"
                        : site.Host == Receiver.BranchYield ? "jumpifmemoryeqyield" : "jumpifmemoryeq",
                        op == 0xcb ? C : op == 0xcc ? B : handler switch
                        {
                            "PatrolZeroFlag" => C, "LinkedNpcHasExtraText" or "Counter" or "BombReward" or "ToiletHandClose" => "00", _ => "01"
                        }, Target(Word(at + site.Size - 2)), ScriptBinding(handler, at));
                    break;
                case >= 0xcd and <= 0xcf:
                    string stopFlag = (1 << (op - 0xcd + 5)).ToString("x2");
                    if (lastOpcode[scope] == 0)
                        Row("jumpifroomflagset", stopFlag, Number(ends[scope] - 1));
                    else
                        // A native stop opcode ends the script itself, even
                        // if its program has a terminal loop rather than end.
                        Row("stopifroomflagset", stopFlag);
                    break;
                case 0xd3: Row("checkflagset", A, Word(at + 2).ToString("x4")); break;
                case 0xd4 or 0xd5: Row("checkmemoryeq", op == 0xd4 ? B : C, payload: ScriptBinding(handler, at)); break;
                case 0xda: Row("checkrupeedisplayupdated"); break;
                case 0xdd: Row("spawnitem", A, B); break;
                case 0xde: Row("giveitem", A, B); break;
                case 0xe3: Row("playsound", A); break;
                case 0xe4: Row("setmusic", A); break;
                case 0xe5: Row("setdisabledobjects", A); break;
                case 0xe7: Row("settileat", A, B); break;
                case 0xe8: Row("settilehere", A); break;
                case 0xeb: Row("initcollisions"); break;
                case >= 0xec and <= 0xef:
                    int direction = op - 0xec;
                    Row("move", (direction * 8).ToString("x2"), A, animation);
                    break;
                case 0xd7 or >= 0xf0 and <= 0xfc:
                    int frames = 0;
                    for (int p = at; p < at + site.Size; p++)
                        frames += _rom[p] == 0xd7 ? _rom[++p] : DelayFrames[_rom[p] - 0xf0];
                    Row("wait", Number(frames));
                    break;
                default: throw new InvalidDataException($"Unsupported script opcode {op:x2} at {at:x}.");
            }
        }
        return result.ToString();
    }

    private string ScriptBinding(string name, int at)
    {
        return name.Replace("{a}", _rom[at + 1].ToString("x2")).Replace("{b}", _rom[at + 2].ToString("x2"))
            .Replace("{c}", _rom[at + 3].ToString("x2")).Replace("{d}", _rom[at + 4].ToString("x2"))
            .Replace("{w}", Word(at + 1).ToString("x4"));
    }

    internal string ScriptText(int id, MessageStyle style)
    {
        if (style == MessageStyle.None) return "";
        string text = style is MessageStyle.Raw or MessageStyle.RawWithoutPosition ? RawDialogue(id) : Dialogue(id);
        if (text.EndsWith(' ')) text = text.TrimEnd(' ') + String.Concat(System.Linq.Enumerable.Repeat(@"\x20", text.Length - text.TrimEnd(' ').Length));
        if (style is MessageStyle.WithoutPosition or MessageStyle.RawWithoutPosition)
            text = Regex.Replace(text, @"\\pos\(\d\)", "");
        if (style == MessageStyle.Shop) text = text.Replace(@"\cmd8(0x0f)", "");
        if (style == MessageStyle.SingleLine) text = Dialogue(id, false).TrimEnd('\n').Replace(@"\n", "");
        return text;
    }
}
