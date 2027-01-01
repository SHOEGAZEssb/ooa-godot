using System.Collections.Concurrent;
using System.Threading;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Oracles;

internal sealed class GeneratedTable
{
    private static readonly ConcurrentDictionary<(string Path, GeneratedTableSchema Schema), Lazy<GeneratedTable>> Cache = new();
    public string Path { get; }
    public GeneratedTableSchema Schema { get; }
    public IReadOnlyList<GeneratedTableRow> Rows { get; }

    private GeneratedTable(
        string path,
        GeneratedTableSchema schema,
        IReadOnlyList<GeneratedTableRow> rows)
    {
        Path = path;
        Schema = schema;
        Rows = rows;
    }

    public static GeneratedTable Load(string path, GeneratedTableSchema schema)
    {
        // include the entire contract so a cache hit cannot bypass validation.
        return Cache.GetOrAdd((path, schema), static key => new Lazy<GeneratedTable>(
            () => LoadUncached(key.Path, key.Schema), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    // common imported decimal parameter table; each caller retains its own
    // source name, destination, domain constraints and optional source column.
    internal static GeneratedTable AddDecimalConstants(string path, string name, Dictionary<string, int> destination,
        bool sourceColumn = false)
    {
        var table = Load(path, new GeneratedTableSchema(name, GeneratedTableKeySemantics.Unique,
            sourceColumn ? ["key", "value", "source"] : ["key", "value"], ["key"], headerRequired: true));
        foreach (var row in table.Rows)
            destination.Add(row.RequiredString(0), row.Decimal(1));
        return table;
    }

    internal static GeneratedTable AddTextEntries(string path, string name, Dictionary<int, string> destination,
        string keyColumn = "text-id", string textColumn = "message-base64", bool sourceColumn = false)
    {
        var table = Load(path, new GeneratedTableSchema(name, GeneratedTableKeySemantics.Unique,
            sourceColumn ? [keyColumn, textColumn, "source"] : [keyColumn, textColumn], [keyColumn], headerRequired: true));
        foreach (var row in table.Rows)
            destination.Add(row.HexWord(0), row.Base64Utf8(1));
        return table;
    }

    private static GeneratedTable LoadUncached(string path, GeneratedTableSchema schema)
    {
        _ = OracleAssetPack.RootFor(path);
        if (!FileAccess.FileExists(path))
            throw new InvalidOperationException($"Generated table '{path}' does not exist.");

        byte[] bytes = OracleAssetCache.ReadBytes(path);
        GeneratedTableManifest.ValidateAsset(path, schema.Version, bytes);
        GeneratedTable table = Parse(path, GeneratedTableSource.Load(path), schema);
        GeneratedTableManifest.ValidateRecordCount(path, table.Rows.Count);
        return table;
    }

    public GeneratedTableRow SingleRow()
    {
        if (Rows.Count != 1)
        {
            throw new InvalidOperationException(
                $"{Path}: schema '{Schema.Name}' expected exactly one data row, got {Rows.Count}.");
        }
        return Rows[0];
    }

    internal static GeneratedTable ParseForValidation(
        string path,
        string source,
        GeneratedTableSchema schema) => Parse(path, new GeneratedTableSource(source), schema);

    private static GeneratedTable Parse(
        string path,
        GeneratedTableSource source,
        GeneratedTableSchema schema)
    {
        var rows = new List<GeneratedTableRow>();
        var uniqueKeys = new Dictionary<string, int>(StringComparer.Ordinal);
        bool matchingHeaderFound = false;
        foreach (GeneratedTableSource.SourceLine line in source.Lines)
        {
            int lineNumber = line.Number;
            if (line.IsHeader)
            {
                string[] header = line.Columns;
                if (header.SequenceEqual(schema.Columns, StringComparer.Ordinal))
                    matchingHeaderFound = true;
                else if (header.Length > 0 &&
                    string.Equals(header[0], schema.Columns[0], StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        $"{path}:{lineNumber}: schema '{schema.Name}' header is " +
                        $"[{string.Join(", ", header)}], expected " +
                        $"[{string.Join(", ", schema.Columns)}].");
                continue;
            }

            int columnCount = line.Columns.Length;
            if (columnCount != schema.Columns.Count)
            {
                throw new InvalidOperationException(
                    $"{path}:{lineNumber}: schema '{schema.Name}' expected " +
                    $"{schema.Columns.Count} columns [{string.Join(", ", schema.Columns)}], " +
                    $"got {columnCount}.");
            }

            string[] columns = line.Columns;
            var row = new GeneratedTableRow(path, lineNumber, schema, columns);
            if (schema.KeySemantics == GeneratedTableKeySemantics.Unique)
            {
                string key = BuildKey(columns, schema.KeyColumns);
                if (uniqueKeys.TryGetValue(key, out int previousLine))
                {
                    throw new InvalidOperationException(
                        $"{path}:{lineNumber}: duplicate unique key " +
                        $"[{DescribeKey(schema, columns)}]; first declared at line {previousLine}.");
                }
                uniqueKeys.Add(key, lineNumber);
            }
            rows.Add(row);
        }

        if (schema.HeaderRequired && !matchingHeaderFound)
        {
            throw new InvalidOperationException(
                $"{path}: schema '{schema.Name}' requires header " +
                $"# {string.Join('\t', schema.Columns)}.");
        }
        return new GeneratedTable(path, schema, rows.AsReadOnly());
    }

    private static string BuildKey(string[] columns, IReadOnlyList<int> indexes) =>
        string.Join('\u001f', indexes.Select(index => columns[index]));

    private static string DescribeKey(
        GeneratedTableSchema schema,
        string[] columns) => string.Join(", ", schema.KeyColumns.Select(index =>
            $"{schema.Columns[index]}='{columns[index]}'"));
}

internal enum GeneratedTableKeySemantics
{
    Unique,
    Grouped,
    Ordered,
    Aliased,
    Repeated
}
