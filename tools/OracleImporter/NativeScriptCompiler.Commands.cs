using System.Collections;
using System.Globalization;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // policies adapt a source macro to a port host. A range may override individual
    // actor bindings without changing how the opcode or its operands are decoded.
    private sealed record HostPolicy(string Actor = "", Receiver Host = Receiver.Default, string Handler = "",
        MessageStyle Style = MessageStyle.Normal, string Group = "", string Animation = "", string After = "")
    {
        internal HostPolicy Apply(Dictionary<string, string> options)
        {
            var result = this;
            foreach (var (key, setting) in options)
            {
                string value = setting == "-" ? "" : setting;
                result = key switch
                {
                    "actor" => result with { Actor = value },
                    "host" => result with { Host = Enum.Parse<Receiver>(value) },
                    "handler" => result with { Handler = value },
                    "style" => result with { Style = Enum.Parse<MessageStyle>(value) },
                    "group" => result with { Group = value },
                    "animation" => result with { Animation = value },
                    "after" => result with { After = value },
                    _ => throw new InvalidDataException($"Unknown command policy {key}.")
                };
            }
            return result;
        }
    }

    private static void BindPrograms(string game, string folder, Dictionary<string, Dictionary<int, ScriptPosition>> maps,
        Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        var sources = maps.SelectMany(pair => pair.Value.GroupBy(entry => entry.Value.Scope)
            .Select(group => (Name: pair.Key.Split('/')[1] + ":" + group.Key, Code: group.ToArray())))
            .ToDictionary(source => source.Name, source => source.Code, StringComparer.Ordinal);
        int At(string label) => symbols[label] is int value ? value :
            throw new InvalidDataException($"Missing {game} script symbol {label}.");
        int Number(string s) => int.Parse(s, CultureInfo.InvariantCulture);
        var shared = new Dictionary<string, HostPolicy>(StringComparer.Ordinal);
        var standard = new HostPolicy();
        var policies = shared;
        string? path = null;
        bool global = false, escaped = false;
        var sites = new List<ScriptSite>();
        void Finish()
        {
            if (path == null) return;
            if (sites.Count == 0) throw new InvalidDataException($"No script sites in {path}.");
            bindings.Scripts.Add(new(path, escaped, global, sites));
            sites = [];
        }

        string[][] lines = DefinitionFields(folder, game + ".bindings").ToArray();
        for (int cursor = 0; cursor < lines.Length; cursor++)
        {
            var words = lines[cursor];
            if (words.Length < 2) throw new InvalidDataException($"Incomplete command binding in {game}.");
            string key = words[1];
            switch (words[0])
            {
                case "table":
                    Finish();
                    if (words.Skip(2).Any(flag => flag is not ("global" or "escaped")))
                        throw new InvalidDataException($"Unknown table option in {key}.");
                    path = key + ".tsv";
                    global = words.Contains("global");
                    escaped = words.Contains("escaped");
                    policies = new(shared, StringComparer.Ordinal);
                    continue;
                case "on":
                    var defaults = Options(words);
                    foreach (string macro in key.Split(','))
                        policies[macro] = policies.GetValueOrDefault(macro, standard).Apply(defaults);
                    continue;
                case "native" when key == "interaction6b_subid00":
                    foreach (int line in new[] {53,54,56,59,63,67,72,76,78})
                        sites.Add(new ScriptSite(key, key, line, At(key + "@substate0"), 52, "", Receiver.ImpaHelp, "",
                            0, MessageStyle.WithoutPosition, null));
                    continue;
                case "native" when key == "nayruSingingCutsceneHandler":
                    sites.AddRange(NayruIntro(maps, symbols));
                    continue;
                case "use": break;
                default: throw new InvalidDataException($"Unknown command directive {words[0]} for {path}.");
            }

            if (!sources.TryGetValue(key, out var code))
                throw new InvalidDataException($"Unknown script scope {key} for {path}.");
            var selection = Options(words);
            if (selection.Keys.Any(k => k is not ("as" or "skip" or "take" or "node" or "label" or "line")))
                throw new InvalidDataException($"Unknown range selector for {key} in {path}.");
            string program = selection.GetValueOrDefault("as", code[0].Value.Scope);
            int skip = Number(selection.GetValueOrDefault("skip", "0"));
            int count = selection.TryGetValue("take", out string? length) ? Number(length) : code.Length - skip;
            if (skip < 0 || count <= 0 || count > code.Length - skip)
                throw new InvalidDataException($"Invalid script range {key}+{skip} ({count} commands) in {path}.");
            int? node = selection.TryGetValue("node", out string? start) ? Number(start) : null;
            var overrides = new Dictionary<int, string[]>();
            while (cursor + 1 < lines.Length && lines[cursor + 1][0] == "at")
            {
                var patch = lines[++cursor];
                foreach (string index in patch[1].Split(','))
                {
                    int ordinal = Number(index);
                    if (ordinal < 0 || ordinal >= count)
                        throw new InvalidDataException($"Invalid command ordinal {key}+{ordinal} in {path}.");
                    overrides.Add(ordinal, patch);
                }
            }
            for (int i = 0; i < count; i++)
            {
                var (line, command) = code[skip + i];
                var policy = policies.GetValueOrDefault(command.Macro, standard);
                string label = selection.GetValueOrDefault("label", command.Label);
                if (label == "program") label = program;
                if (selection.TryGetValue("line", out string? fixedLine))
                    line = fixedLine == "entry" ? sources[key.Split(':')[0] + ":" + program][0].Value.EntryLine : Number(fixedLine);
                if (overrides.TryGetValue(i, out var patch))
                {
                    var options = Options(patch);
                    if (options.Remove("node", out string? index)) node = Number(index);
                    if (options.Remove("line", out string? number)) line = Number(number);
                    if (options.Remove("label", out string? name)) label = name;
                    else if (node.HasValue) label = "node" + node;
                    policy = policy.Apply(options);
                }
                else if (node.HasValue) label = "node" + node;
                node++;
                int group = policy.Group switch
                {
                    "" => 0,
                    "Text" => ScriptTextGroup(command, rom),
                    "GenericText" => sites.First(s => s.Host == Receiver.Default && rom[s.Offset] == 0x98).Offset,
                    "HarpSong" => At("interactionCodec5"),
                    string value when value.StartsWith("Count", StringComparison.Ordinal) => Number(value[5..]),
                    string value => At(value.Split('+')[0]) + Number(value.Split('+')[1])
                };
                var site = new ScriptSite(program, label, line, command.Address, command.Length, policy.Actor,
                    policy.Host, ScriptReceiver(policy.Handler, rom, command), group, policy.Style,
                    policy.Animation == "" ? null : ScriptAnimation(policy.Animation, game, symbols, rom));
                sites.Add(site);
                if (policy.After.Length != 0) AddHostSteps(policy.After, site, command, sites, game, symbols, rom);
            }
        }
        Finish();

        static Dictionary<string, string> Options(string[] fields)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string field in fields.Skip(2))
            {
                var pair = field.Split('=', 2);
                if (pair.Length != 2 || !result.TryAdd(pair[0], pair[1]))
                    throw new InvalidDataException($"Invalid option {field} in {fields[0]} {fields[1]}.");
            }
            return result;
        }
    }

    private static IEnumerable<string[]> DefinitionFields(string root, string file)
    {
        foreach (string line in File.ReadLines(Path.Combine(root, file)))
            if (line.Length > 0 && !line.StartsWith('#')) yield return line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static int ScriptTextGroup(ScriptPosition command, byte[] rom)
    {
        string name = command.Operands[0].TrimStart('<');
        return name.StartsWith("TX_", StringComparison.Ordinal) ? Convert.ToInt32(name.Substring(3, 2), 16)
            : rom[command.Address + 1];
    }

    private static void AddHostSteps(string after, ScriptSite site, ScriptPosition command, List<ScriptSite> sites,
        string game, Hashtable symbols, byte[] rom)
    {
        string[] fields = after.Split(':');
        Receiver host = Enum.Parse<Receiver>(fields[0]);
        var next = site with { Host = host, Handler = "", Style = MessageStyle.Normal, Group = 0, Animation = null };
        if (host is Receiver.GenericLoaded or Receiver.GenericTalk)
        {
            sites.Add(next with { Host = Receiver.GenericInit, Actor = fields[1] });
            sites.Add(next with { Host = Receiver.GenericCheck, Actor = fields[1] });
            sites.Add(next with
            {
                Group = host == Receiver.GenericTalk && command.Length == 2 ? ScriptTextGroup(command, rom) : 0,
                Handler = fields.Length == 3 ? "pos" : "",
                Style = fields.Length == 3 ? MessageStyle.WithoutPosition : MessageStyle.Normal
            });
            sites.Add(next with { Host = Receiver.GenericLoop });
        }
        else if (host == Receiver.TradeJump)
        {
            for (int i = 1; i < site.Group; i++) sites.Add(next);
        }
        else sites.Add(host switch
        {
            Receiver.SetAnimation => next with { Animation = ScriptAnimation(fields[1], game, symbols, rom) },
            Receiver.Entry => next with { Label = fields[1] },
            _ => next
        });
    }
}
