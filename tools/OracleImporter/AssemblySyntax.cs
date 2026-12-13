using System.Collections.ObjectModel;

namespace Oracles.Importer;

/// <summary>Retains blanks, comments and unrecognized lines so queries can preserve source order.</summary>
public enum AssemblyNodeKind
{
    Blank,
    Comment,
    Label,
    Directive,
    Data,
    MacroInvocation,
    Instruction,
    Constant,
    Unrecognized,
}

/// <summary>
/// Retains raw source and conditional activity alongside parsed operands for diagnostics and queries.
/// </summary>
public sealed record AssemblyNode(
    AssemblyNodeKind Kind,
    SourceSpan Span,
    string RawText,
    string Code,
    string Comment,
    string Name,
    IReadOnlyList<string> Operands,
    bool IsActive,
    string? EnclosingGlobalLabel);

/// <summary>NodeIndex addresses the unfiltered source stream, including inactive branches.</summary>
public sealed record AssemblyLabel(
    string Name,
    SourceSpan Span,
    int NodeIndex,
    bool IsLocal,
    bool IsActive);

/// <summary>Retains the defining expression for evaluation by the consuming import stage.</summary>
public sealed record AssemblyConstant(
    string Name,
    string Expression,
    SourceSpan Span,
    int NodeIndex,
    bool IsActive);

internal static class ReadOnly
{
    public static IReadOnlyList<T> List<T>(IEnumerable<T> values) =>
        new ReadOnlyCollection<T>(values.ToArray());

    public static IReadOnlyDictionary<TKey, IReadOnlyList<TValue>> MultiMap<TKey, TValue>(
        Dictionary<TKey, List<TValue>> source)
        where TKey : notnull
    {
        var result = new Dictionary<TKey, IReadOnlyList<TValue>>(
            source.Count,
            source.Comparer);
        foreach ((TKey key, List<TValue> values) in source)
            result.Add(key, new ReadOnlyCollection<TValue>(values.ToArray()));
        return new ReadOnlyDictionary<TKey, IReadOnlyList<TValue>>(result);
    }
}
