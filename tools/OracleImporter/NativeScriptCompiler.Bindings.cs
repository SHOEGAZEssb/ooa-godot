using System.Collections;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // script animations select an OAM pointer table and a labelled stream independently.
    // The host can request a prefix for transient movements that stop before a loop.
    private static NativeAnimation ScriptAnimation(string key, string game, Hashtable symbols, byte[] rom)
    {
        string[] fields = key.Split('/');
        if (fields.Length is not (2 or 3) || symbols["interaction" + fields[0] + "OamDataPointers"] is not int pointers ||
            symbols["interactionAnimation" + fields[1]] is not int start)
            throw new InvalidDataException($"Unknown {game} animation {key}.");
        int end = start;
        if (fields.Length == 3) end += int.Parse(fields[2]) * NativeAnimation.FrameSize;
        else
            while (end < rom.Length - 1 && rom[end] != byte.MaxValue) end += NativeAnimation.FrameSize;
        if (end <= start || end >= rom.Length - 1)
            throw new InvalidDataException($"Invalid {game} animation range {key}.");
        byte frames = checked((byte)((end - start) / NativeAnimation.FrameSize));
        bool loop = rom[end] == byte.MaxValue && end + 1 + rom[end + 1] - 256 > start;
        return new(start, pointers, (byte)(game == "ages" ? 0x14 : 0x13), frames, true, loop);
    }

    private static string ScriptReceiver(string template, byte[] rom, ScriptPosition command)
    {
        if (template.Length == 0) return "";
        var args = command.Operands;
        string first = args.FirstOrDefault() ?? "";
        string operands = string.Join(", ", args);
        string Bind(string value) => BindReceiver(value, rom, command);
        return Regex.Replace(template.Replace('~', ' '), @"@\w+", match => match.Value switch
        {
            "@instruction" => Bind((command.Macro + " " + operands).TrimEnd()),
            "@operands" => Bind(operands),
            "@call" => Bind(operands.StartsWith("scriptHelp.", StringComparison.Ordinal) ? operands[11..] : operands),
            "@literal" => first,
            "@helper" => Bind(first.Split('.')[^1]),
            "@first" => Bind(first),
            "@pair" => Bind(string.Join(':', args.Take(2))),
            "@addText" => command.Macro + " " + first + ",   " + args[1],
            "@text" => first[^4..],
            "@locked" => "nonexitabletext " + first[^4..],
            "@priority" => first[^2..],
            "@bit" => (rom[command.Address] & 7).ToString(),
            "@end" => "\0",
            string token when token.StartsWith("@hex", StringComparison.Ordinal) =>
                rom[command.Address + int.Parse(token[4..])].ToString("x2"),
            string token when token.StartsWith("@dec", StringComparison.Ordinal) =>
                rom[command.Address + int.Parse(token[4..])].ToString(),
            _ => throw new InvalidDataException($"Unknown receiver formatter {match.Value}.")
        });
    }

    private static string BindReceiver(string receiver, byte[] rom, ScriptPosition position)
    {
        // preserve symbolic host binding names while locating embedded numeric operands in the instruction.
        if (!Regex.IsMatch(receiver, @"^[A-Za-z0-9_$.<>:@,\-+ ()]+$")) throw new InvalidDataException($"Invalid script receiver {receiver}.");
        int at = position.Address;
        for (int i = position.Length - 1; i >= 1; i--)
        {
            string token = "$" + rom[at + i].ToString("x2");
            receiver = Regex.Replace(receiver, Regex.Escape(token) + "(?![0-9a-f])", "$$" + "{" + (char)('a' + i - 1) + "}");
        }
        if (position.Length >= 3)
        {
            string address = "$" + (rom[at + 1] + rom[at + 2] * 256).ToString("x4");
            receiver = receiver.Replace(address, "$" + "{w}");
        }
        return receiver;
    }
}
