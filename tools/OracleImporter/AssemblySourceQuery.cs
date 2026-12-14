using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oracles.Importer;

/// <summary>Projects source nodes into the PowerShell importer's JSON representation.</summary>
public static class AssemblySourceQuery
{
    /// <summary>
    /// Label-scoped queries use active blocks. Unscoped queries retain inactive nodes and match names
    /// case-insensitively.
    /// </summary>
    public static IReadOnlyList<AssemblyNodeQueryResult> Select(
        AssemblySourceFile file,
        string command,
        string? label = null,
        string? name = null)
    {
        IEnumerable<AssemblyNode> nodes = command switch
        {
            "NODES" => file.Nodes,
            "LABEL_NODES" => file.GetActiveLabelBlockNodes(
                Required(label, command, "label")),
            "LABELS" => file.Nodes.Where(node =>
                node.Kind == AssemblyNodeKind.Label),
            "DATA_DIRECTIVES" => Scope(file, label).Where(node =>
                node.Kind == AssemblyNodeKind.Data),
            "MACRO_INVOCATIONS" => Scope(file, label).Where(node =>
                node.Kind == AssemblyNodeKind.MacroInvocation),
            "INSTRUCTIONS" => Scope(file, label).Where(node =>
                node.Kind == AssemblyNodeKind.Instruction),
            "CONSTANTS" => Scope(file, label).Where(node =>
                node.Kind == AssemblyNodeKind.Constant),
            _ => throw new InvalidDataException(
                $"Unknown assembly node query '{command}'."),
        };
        if (!string.IsNullOrEmpty(name))
        {
            nodes = nodes.Where(node =>
                string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase));
        }
        return nodes.Select(ToResult).ToArray();
    }

    /// <summary>Serializes <see cref="Select"/> results with symbolic node kinds.</summary>
    public static string Serialize(
        AssemblySourceFile file,
        string command,
        string? label = null,
        string? name = null) =>
        JsonSerializer.Serialize(Select(file, command, label, name));

    /// <summary>Serializes only active nodes starting in the half-open source range.</summary>
    public static string SerializeRange(AssemblySourceFile file, int start, int end) =>
        JsonSerializer.Serialize(SelectRange(file, start, end));

    public static IEnumerable<AssemblyNodeQueryResult> SelectRange(AssemblySourceFile file, int start, int end) =>
        file.GetNodesInRange(start, end).Where(node => node.IsActive).Select(ToResult);

    private static IEnumerable<AssemblyNode> Scope(
        AssemblySourceFile file,
        string? label) =>
        string.IsNullOrEmpty(label)
            ? file.Nodes
            : file.GetActiveLabelBlockNodes(label);

    private static string Required(
        string? value,
        string command,
        string field) =>
        !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidDataException(
                $"{command} requires a {field}.");

    private static AssemblyNodeQueryResult ToResult(AssemblyNode node)
    {
        string code = node.Code.Trim();
        string operandText = code.StartsWith(node.Name, StringComparison.OrdinalIgnoreCase)
            ? code[node.Name.Length..].Trim()
            : string.Join(", ", node.Operands);
        if (node.Kind == AssemblyNodeKind.MacroInvocation && operandText.StartsWith(','))
            operandText = operandText[1..].TrimStart();
        return new AssemblyNodeQueryResult(
            node.Kind.ToString(),
            node.Name,
            node.Operands,
            operandText,
            node.RawText,
            node.Code,
            node.Comment,
            node.IsActive,
            node.EnclosingGlobalLabel,
            node.Span.Start.Path,
            node.Span.Start.Line,
            node.Span.Start.Column,
            node.Span.Start.Offset,
            node.Span.Length);
    }
}

/// <summary>Carries both parsed operands and source coordinates across the JSON boundary.</summary>
public sealed record AssemblyNodeQueryResult(
    string Kind,
    string Name,
    IReadOnlyList<string> Operands,
    string OperandText,
    string RawText,
    string Code,
    string Comment,
    bool IsActive,
    string? EnclosingGlobalLabel,
    string Path,
    int Line,
    int Column,
    int Offset,
    int Length)
{
    // Data and object macros frequently contain only hex byte literals. Keep
    // expression handling in the caller when a row contains anything else.
    [JsonIgnore]
    public int[]? LiteralBytes
    {
        get
        {
            var bytes = new int[Operands.Count];
            for (int i = 0; i < bytes.Length; i++)
            {
                string operand = Operands[i];
                if (operand.Length is not (2 or 3) || operand[0] != '$' ||
                    !int.TryParse(operand.AsSpan(1), NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out bytes[i]))
                    return null;
            }
            return bytes;
        }
    }
}
