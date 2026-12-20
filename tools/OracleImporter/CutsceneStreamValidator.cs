using System.Text;

namespace Oracles.Importer;

/// <summary>Validate the in-memory command streams before publishing the import cache.</summary>
public static class CutsceneStreamValidator
{
    private sealed record Schema(string ActorShape, string Arg0Shape, string Arg1Shape, string PayloadShape);
    public static void Validate(IReadOnlyDictionary<string, byte[]> files)
    {
        const string header = "# script\tlabel\tindex\tsource-line\topcode\tactor\targ0\targ1\tpayload-base64";
        const string vocabulary = "common/cutscenes/script_command_vocabulary.tsv";
        var utf8 = new UTF8Encoding(false, true);
        var schemas = new Dictionary<string, Schema>(StringComparer.OrdinalIgnoreCase);
        foreach (string row in utf8.GetString(files[vocabulary]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            string[] fields = row.Split('\t');
            if (fields.Length != 12 || !schemas.TryAdd(fields[0], new(fields[4], fields[5], fields[6], fields[7])))
                throw new InvalidDataException($"Malformed or duplicate command schema in {vocabulary}: {row}");
        }
        int commands = 0;
        foreach (var (path, data) in files)
        {
            if (!path.EndsWith(".tsv", StringComparison.Ordinal) || !data.AsSpan().StartsWith("# script"u8)) continue;
            string[] rows = utf8.GetString(data).Split('\n');
            if (rows[0].Replace("`t", "\t") != header) continue;
            for (int i = 1; i < rows.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(rows[i])) continue;
                string[] columns = rows[i].Split('\t');
                if (columns.Length != 9)
                    throw new InvalidDataException($"{path}:{i + 1}: cutscene command has {columns.Length} columns instead of 9.");
                string opcode = columns[4];
                if (!schemas.TryGetValue(opcode, out var schema))
                    throw new InvalidDataException($"{path}:{i + 1}: emitted cutscene opcode '{opcode}' has no command schema entry.");
                string payload;
                try { payload = utf8.GetString(Convert.FromBase64String(columns[8])); }
                catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
                {
                    throw new InvalidDataException($"{path}:{i + 1}: emitted opcode '{opcode}' has invalid UTF-8 base64 payload.", ex);
                }
                if (opcode == "checkflagset" && !CutsceneWramFlag.TryDecode(columns[6], columns[7], out _))
                    throw new InvalidDataException($"{path}:{i + 1}: {columns[0]}:{columns[1]}[{columns[2]}] line {columns[3]} " +
                        $"({opcode}) invalid WRAM flag bit '${columns[6]}' at '${columns[7]}'.");
                Check("actor", schema.ActorShape, columns[5]);
                Check("arg0", schema.Arg0Shape, columns[6]);
                Check("arg1", schema.Arg1Shape, columns[7]);
                Check("payload", schema.PayloadShape, payload);
                commands++;

                void Check(string field, string shape, string value)
                {
                    if (CutsceneFieldShape.IsValid(shape, value)) return;
                    string shown = value.Length == 0 ? "<empty>" : value.Replace("\0", "\\0");
                    throw new InvalidDataException($"{path}:{i + 1}: emitted opcode '{opcode}' field '{field}' has '{shown}', expected schema shape '{shape}'.");
                }
            }
        }
        if (commands == 0)
            throw new InvalidDataException("No in-memory cutscene command streams were available for schema validation.");
    }
}
