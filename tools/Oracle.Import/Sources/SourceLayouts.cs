using Oracle.Core;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Oracle.Import;

internal static class SourceLayouts
{
    private static readonly Regex GroupLabel = new(@"^roomLayoutGroup([0-9])Table:$");
    private static readonly Regex RoomLabel = new(@"^room[0-9a-f]{4}$");

    internal static LayoutPack Import(string sourceRoot, Game game)
    {
        var name = game.ToString().ToLowerInvariant();
        var data = Path.Combine(sourceRoot, "data", name);
        var aliases = ReadPayloadLabels(Path.Combine(data, "roomLayoutData.s"));
        var layouts = new List<RoomLayout>(LayoutPack.GroupCount(game) * 256);
        ReadTable("small", large: false, "smallRoomLayoutTables.s", "m_RoomLayoutPointer");
        ReadTable("large", large: true, "largeRoomLayoutTables.s", "m_RoomLayoutDictPointer");
        return new LayoutPack(game, layouts);

        void ReadTable(string size, bool large, string filename, string pointerMacro)
        {
            var group = -1;
            var count = 0;
            var dictionarySeen = false;
            foreach (var (position, tokens) in ReadTokens(Path.Combine(data, filename)))
            {
                var match = GroupLabel.Match(tokens[0]);
                if (tokens.Length == 1 && match.Success)
                {
                    if (group >= 0 && count != 256)
                        throw new InvalidDataException($"{position}: group {group} has {count} layouts, expected 256.");

                    group = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (group != layouts.Count / 256 || group >= LayoutPack.GroupCount(game) ||
                        LayoutPack.IsLargeGroup(game, group) != large)
                        throw new InvalidDataException($"{position}: unexpected {size} group {group}.");

                    count = 0;
                    dictionarySeen = !large;
                    continue;
                }

                if (!dictionarySeen && group >= 0 && tokens is [".incbin", var include] &&
                    include == $"\"rooms/{name}/dictionary{group}.bin\"")
                {
                    dictionarySeen = true;
                    continue;
                }

                if (group < 0 || !dictionarySeen || count >= 256 || tokens.Length != 3 ||
                    tokens[0] != pointerMacro || !RoomLabel.IsMatch(tokens[1]) || tokens[2] != $"room{group:x2}00")
                    throw new InvalidDataException($"{position}: invalid or unsupported room pointer.");

                var label = tokens[1];
                var payload = aliases.TryGetValue(label, out var value)
                    ? value
                    : throw new InvalidDataException($"{position}: no payload declaration for {label}.");
                var path = Path.Combine(sourceRoot, "rooms", name, size, payload + ".bin");
                var tiles = File.ReadAllBytes(path);
                if (tiles.Length != (large ? 176 : 80))
                    throw new InvalidDataException($"{position}: {label} points to a malformed {path}.");

                layouts.Add(new RoomLayout(large, tiles));
                count++;
            }

            var expectedGroups = large ? LayoutPack.GroupCount(game) : LayoutPack.GroupCount(game) - 2;
            if (count != 256 || layouts.Count != expectedGroups * 256)
                throw new InvalidDataException($"{filename}: incomplete {game} {size} layout table.");
        }
    }

    private static Dictionary<string, string> ReadPayloadLabels(string path)
    {
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var pending = new List<string>();
        foreach (var (position, tokens) in ReadTokens(path))
        {
            if (tokens is [var label] && label.EndsWith(':') && RoomLabel.IsMatch(label[..^1]))
            {
                pending.Add(label[..^1]);
                continue;
            }

            if (tokens is not ["m_RoomLayoutData", var payload] || !RoomLabel.IsMatch(payload))
                throw new InvalidDataException($"{position}: unexpected room payload directive.");

            pending.Add(payload);
            foreach (var alias in pending)
                if (!aliases.TryAdd(alias, payload))
                    throw new InvalidDataException($"{position}: duplicate room label {alias}.");
            pending.Clear();
        }

        if (pending.Count != 0)
            throw new InvalidDataException($"{path}: unbound room label {pending[0]}.");

        return aliases;
    }

    private static IEnumerable<(string Position, string[] Tokens)> ReadTokens(string path)
    {
        var lineNumber = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNumber++;
            var tokens = line.Split(';', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 0)
                yield return ($"{path}:{lineNumber}", tokens);
        }
    }
}
