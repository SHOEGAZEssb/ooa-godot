using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private readonly Dictionary<int, string> _dialogue = [];
    private readonly HashSet<int> _textStarts = [];
    private const int DictionaryGroups = 4;
    private const int TextBaseSplit = 0x2c;
    private const int MaxTextDepth = 32;

    private void ReadDialogue()
    {
        // the next named message can begin before the preceding one terminates.
        int tableStart = _symbols["textTableENG"];
        int groupCount = Word(tableStart) / sizeof(ushort);
        for (int group = DictionaryGroups; group < groupCount; group++)
        {
            int offset = Word(tableStart + group * sizeof(ushort));
            if (offset == Word(tableStart)) continue;
            int count = _ages ? 0x16 : 0x1d;
            for (int next = group + 1; next < groupCount; next++)
            {
                int limit = Word(tableStart + next * sizeof(ushort));
                if (limit <= offset) continue;
                count = (limit - offset) / sizeof(ushort);
                break;
            }
            for (int i = 0; i < count; i++) _textStarts.Add(MessageOffset(group, i));
        }
        foreach (var table in _symbols.Dialogue)
        {
            _token.ThrowIfCancellationRequested();
            bool separatePosition = table.Header.Contains("position", StringComparison.Ordinal);
            var rows = new StringBuilder(table.Header).Append('\n');
            foreach (var (id, source) in table.Entries)
            {
                string path = table.Path;
                string message = TableMessage(path, id);
                rows.Append($"{id:x4}\t");
                if (separatePosition)
                {
                    int position = path is "objects/room_entry_text.tsv" or "cutscenes/nayru_intro_text.tsv" ? -1 : 0;
                    if (path == "map/texts.tsv" && _ages)
                    {
                        Match control = Regex.Match(message, @"\\pos\((\d)\)");
                        if (control.Success) position = control.Groups[1].Value[0] - '0';
                        message = Regex.Replace(message, @"\\pos\(\d\)", "");
                    }
                    else if (path != "map/texts.tsv" && message.StartsWith(@"\pos(", StringComparison.Ordinal))
                    {
                        position = message[5] - '0';
                        message = message[7..];
                    }
                    rows.Append(position).Append('\t');
                }
                if (_ages && path is "cutscenes/dimitri_texts.tsv" or "cutscenes/post_d7_texts.tsv"
                    or "objects/great_fairy_text.tsv" or "objects/lynna_shop_texts.tsv" or "objects/moonlit_grotto_text.tsv"
                    or "objects/room149_family_texts.tsv" or "objects/spirits_grave_text.tsv"
                    or "objects/tokay_interaction_texts.tsv" or "objects/wing_dungeon_text.tsv")
                    message = Regex.Replace(message, @"\\pos\(\d\)", "");
                if (path is "objects/lynna_shop_texts.tsv" or "npcs/texts.tsv")
                    message = Regex.Replace(message, @"\\cmd8\(0x(?:0d|0e|0f|11)\)", "");
                // TX_211c is non-exitable. Both branch scripts replace the suspended
                // textbox before textOptionCode@state03 can follow its trailing command.
                if (!_ages && path == "npcs/texts.tsv" && id == 0x211c)
                    message = message.Replace(@"\cmd8(0x13)", "");
                rows.Append(Base64(message));
                if (source.Length != 0) rows.Append('\t').Append(source);
                rows.Append('\n');
            }
            Add(table.Path, Encoding.UTF8.GetBytes(rows.ToString()));
        }
    }

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private string TableMessage(string path, int id)
    {
        // each consumer owns a different boundary: raw command, call target or physical fallthrough.
        switch (path)
        {
            case "cutscenes/cheval_text.tsv":
                return RawDialogue(id);
            case "cutscenes/rafton_text.tsv":
                return id == 0x270a ? RawDialogue(id) : Dialogue(id);
            case "cutscenes/dimitri_texts.tsv":
            case "objects/tingle_texts.tsv":
                return Dialogue(id, followNext: false);
            case "objects/lynna_shop_texts.tsv":
                return Dialogue(id, followNext: false) + (id == 0x0e2a ? Dialogue(0x0e2b, followNext: false) : "");
            case "metadata/gasha_text.tsv":
                // the Seasons source importer treats the leading blank line of TX_3502 as an empty entry.
                return RawDialogue(id).Replace(@"\jump(TX_3502)", _ages ? RawDialogue(0x3502) : "");
            case "cutscenes/nayru_intro_text.tsv":
                return Dialogue(id).Replace(@"\x20", " ");
            default:
                return Dialogue(id);
        }
    }

    private int MessageOffset(int group, int index)
    {
        int table = _symbols["textTableENG"];
        int pointers = table + Word(table + group * sizeof(ushort));
        int origin = _symbols[group < TextBaseSplit ? "textOffset1Table" : "textOffset2Table"];
        return Address(_rom[origin], Word(origin + 1)) + Word(pointers + index * sizeof(ushort));
    }

    private string Dialogue(int id, bool followNext = true)
    {
        if (followNext && _dialogue.TryGetValue(id, out string? cached)) return cached;
        var result = new StringBuilder();
        int group = (id >> 8) + DictionaryGroups;
        DecodeText(result, MessageOffset(group, id & 255), group, 0, false, followNext);
        return followNext ? _dialogue[id] = result.ToString() : result.ToString();
    }

    private string RawDialogue(int id)
    {
        var result = new StringBuilder();
        int group = (id >> 8) + DictionaryGroups;
        DecodeText(result, MessageOffset(group, id & 255), group, 0, true, false);
        return result.ToString();
    }

    private void DecodeText(StringBuilder text, int cursor, int group, int depth, bool standalone, bool followNext)
    {
        if (depth > MaxTextDepth) throw new InvalidDataException($"Recursive text at {cursor:x}.");
        const string upper = "ÀÂÄÆÇÈÉÊËÎÏÑÖŒÙÛÜ", lower = "àâäæçèéêëîïñöœùûü";
        int start = cursor;
        bool positionSeen = false;
        while (true)
        {
            if (cursor != start && _textStarts.Contains(cursor))
            {
                if (!followNext) return;
                positionSeen = false;
            }
            int code = _rom[cursor++];
            if (code == 0) return;
            if (code is >= 2 and <= 5)
            {
                DecodeText(text, MessageOffset(code - 2, _rom[cursor++]), group, depth + 1, false, true);
                if ((!_ages || !followNext) && _textStarts.Contains(cursor) && text.Length != 0 && text[^1] == '\n')
                {
                    text.Length--;
                    text.Append(@"\n");
                }
                continue;
            }
            if (code is 7 or 15 && _rom[cursor] < 0xfc)
            {
                if (standalone)
                {
                    string op = code == 7 ? "jump" : "call";
                    text.Append($"\\{op}(TX_{group - DictionaryGroups:x2}{_rom[cursor++]:x2})");
                    continue;
                }
                DecodeText(text, MessageOffset(group, _rom[cursor++]), group, depth + 1, false, followNext);
                if (code == 7) return;
                continue;
            }
            if (code is >= 6 and < 16)
            {
                int parameter = _rom[cursor++];
                if (code == 12 && parameter >> 3 == 4 && _ages)
                {
                    if (positionSeen) continue;
                    positionSeen = true;
                }
                text.Append(code switch
                {
                    6 when parameter >= 128 => $"\\item(0x{parameter & 127:x2})",
                    6 when parameter == 0x1c => "♪",
                    6 when parameter == 0x57 => "▲",
                    6 => $"\\sym(0x{parameter:x2})",
                    9 when parameter < 128 => $"\\col({parameter})",
                    9 => $"\\col(0x{parameter:x2})",
                    10 => parameter switch
                    {
                        0 => @"\Link", 1 => @"\Child", 2 => @"\secret1", 3 => @"\secret2",
                        _ => throw new InvalidDataException($"Invalid name selector {parameter:x2}.")
                    },
                    11 => $"\\charsfx(0x{parameter:x2})",
                    12 => (parameter >> 3) switch
                    {
                        0 => $"\\speed({parameter & 3})", 1 => @"\num1", 2 => @"\opt()", 3 => @"\stop",
                        4 => $"\\pos({parameter & 3})", 5 => @"\heartpiece", 6 => @"\num2", 7 => @"\slow()",
                        _ => throw new InvalidDataException($"Invalid text control {parameter:x2}.")
                    },
                    13 => $"\\wait({parameter})",
                    14 => $"\\sfx(0x{parameter:x2})",
                    15 => $"\\call(0x{parameter:x2})",
                    _ => $"\\cmd{code:x}(0x{parameter:x2})"
                });
                continue;
            }
            if (code is 0xb8 or 0xba && _rom[cursor] == code + 1)
            {
                cursor++;
                text.Append(code == 0xb8 ? @"\abtn" : @"\bbtn");
                continue;
            }
            if (code == 1)
            {
                int end = text.Length;
                while (text.Length != 0 && text[^1] == ' ') text.Length--;
                int spaces = end - text.Length;
                for (int i = 0; i < spaces; i++) text.Append(@"\x20");
                text.Append((!followNext || !_ages) && _textStarts.Contains(cursor) ? @"\n" : "\n");
                continue;
            }
            text.Append(code switch
            {
                0x10 => @"\circle", 0x11 => @"\club", 0x12 => @"\diamond", 0x13 => @"\spade",
                0x14 => @"\heart", 0x15 => "↑", 0x16 => "↓", 0x17 => "←", 0x18 => "→",
                0x19 => @"\times", 0x5c => "~",
                >= 0x20 and < 0x80 => ((char)code).ToString(),
                >= 0x80 and <= 0x90 => upper[code - 0x80].ToString(),
                >= 0xa0 and <= 0xb0 => lower[code - 0xa0].ToString(),
                _ => $"\\x{code:x2}"
            });
        }
    }
}
