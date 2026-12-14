using System.Text;
using System.Text.Json;

namespace Oracles.Importer;

/// <summary>Validate the in-memory command streams before publishing the import cache.</summary>
public static class CutsceneStreamValidator
{
    private sealed record Schema(string ActorShape, string Arg0Shape, string Arg1Shape, string PayloadShape);
    private sealed record Table(string Path, string[] Rows);
    private sealed record Request(string Header, Dictionary<string, Schema> Schemas, Table[] Tables);

    public static void Validate(string json)
    {
        var request = JsonSerializer.Deserialize<Request>(json)
            ?? throw new InvalidDataException("Missing cutscene validation request.");
        var schemas = new Dictionary<string, Schema>(request.Schemas, StringComparer.OrdinalIgnoreCase);
        var utf8 = new UTF8Encoding(false, true);
        int commands = 0;
        foreach (Table table in request.Tables)
        {
            if (table.Rows.Length == 0 || table.Rows[0] != request.Header)
                throw new InvalidDataException($"{table.Path} lacks the normalized command header.");
            for (int i = 1; i < table.Rows.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(table.Rows[i])) continue;
                string[] columns = table.Rows[i].Split('\t');
                if (columns.Length != 9)
                    throw new InvalidDataException($"{table.Path}:{i + 1}: cutscene command has {columns.Length} columns instead of 9.");
                string opcode = columns[4];
                if (!schemas.TryGetValue(opcode, out var schema))
                    throw new InvalidDataException($"{table.Path}:{i + 1}: emitted cutscene opcode '{opcode}' has no command schema entry.");
                string payload;
                try { payload = utf8.GetString(Convert.FromBase64String(columns[8])); }
                catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
                {
                    throw new InvalidDataException($"{table.Path}:{i + 1}: emitted opcode '{opcode}' has invalid UTF-8 base64 payload.", ex);
                }
                Check("actor", schema.ActorShape, columns[5]);
                Check("arg0", schema.Arg0Shape, columns[6]);
                Check("arg1", schema.Arg1Shape, columns[7]);
                Check("payload", schema.PayloadShape, payload);
                commands++;

                void Check(string field, string shape, string value)
                {
                    if (CutsceneFieldShape.IsValid(shape, value)) return;
                    string shown = value.Length == 0 ? "<empty>" : value.Replace("\0", "\\0");
                    throw new InvalidDataException($"{table.Path}:{i + 1}: emitted opcode '{opcode}' field '{field}' has '{shown}', expected schema shape '{shape}'.");
                }
            }
        }
        if (commands == 0)
            throw new InvalidDataException("No in-memory cutscene command streams were available for schema validation.");
    }
}
