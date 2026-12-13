using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

/// <summary>Indexes one parse in source order. Unfiltered lookups include inactive conditional branches.</summary>
public sealed class AssemblySourceFile
{
    private readonly int[] _lineStarts;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<AssemblyLabel>> _labels;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<AssemblyConstant>> _constants;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<AssemblyNode>> _directives;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<AssemblyNode>> _macros;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<AssemblyNode>> _instructions;

    internal AssemblySourceFile(
        string relativePath,
        string fullPath,
        string text,
        string[] lines,
        int[] lineStarts,
        IReadOnlyList<AssemblyNode> nodes,
        Dictionary<string, List<AssemblyLabel>> labels,
        Dictionary<string, List<AssemblyConstant>> constants,
        Dictionary<string, List<AssemblyNode>> directives,
        Dictionary<string, List<AssemblyNode>> macros,
        Dictionary<string, List<AssemblyNode>> instructions)
    {
        RelativePath = relativePath;
        FullPath = fullPath;
        Text = text;
        Lines = new ReadOnlyCollection<string>(lines);
        _lineStarts = lineStarts;
        Nodes = nodes;
        _labels = ReadOnly.MultiMap(labels);
        _constants = ReadOnly.MultiMap(constants);
        _directives = ReadOnly.MultiMap(directives);
        _macros = ReadOnly.MultiMap(macros);
        _instructions = ReadOnly.MultiMap(instructions);
    }

    public string RelativePath { get; }

    public string FullPath { get; }

    public string Text { get; }

    public IReadOnlyList<string> Lines { get; }

    public IReadOnlyList<AssemblyNode> Nodes { get; }

    public IReadOnlyDictionary<string, IReadOnlyList<AssemblyLabel>> Labels => _labels;

    public IReadOnlyDictionary<string, IReadOnlyList<AssemblyConstant>> Constants => _constants;

    public IReadOnlyDictionary<string, IReadOnlyList<AssemblyNode>> Directives => _directives;

    public IReadOnlyDictionary<string, IReadOnlyList<AssemblyNode>> Instructions => _instructions;

    /// <summary>Accepts offsets through the end of the source, including EOF.</summary>
    public SourcePosition PositionAt(int offset)
    {
        if (offset < 0 || offset > Text.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));

        int lineIndex = Array.BinarySearch(_lineStarts, offset);
        if (lineIndex < 0)
            lineIndex = ~lineIndex - 1;
        lineIndex = Math.Max(0, lineIndex);
        return new SourcePosition(
            RelativePath,
            offset,
            lineIndex + 1,
            offset - _lineStarts[lineIndex] + 1);
    }

    public IReadOnlyList<AssemblyLabel> GetLabels(string name) =>
        _labels.TryGetValue(name, out IReadOnlyList<AssemblyLabel>? labels)
            ? labels
            : Array.Empty<AssemblyLabel>();

    /// <summary>Requires a single definition across all branches.</summary>
    /// <exception cref="AssemblySourceException">The label is missing or ambiguous.</exception>
    public AssemblyLabel RequireUniqueLabel(string name)
    {
        IReadOnlyList<AssemblyLabel> labels = GetLabels(name);
        if (labels.Count == 0)
            throw new AssemblySourceException(
                $"{RelativePath}: label '{name}' was not found.");
        if (labels.Count != 1)
        {
            string locations = string.Join(", ", labels.Select(label => label.Span.Start));
            throw new AssemblySourceException(
                $"{RelativePath}: label '{name}' is ambiguous at {locations}.");
        }
        return labels[0];
    }

    /// <summary>Starts after the label line by default. Including the label starts at its source offset.</summary>
    public string GetLabelBlockText(string name, bool includeLabel = false)
    {
        AssemblyLabel label = RequireUniqueLabel(name);
        int endNode = FindLabelBlockEnd(label);
        int startOffset = includeLabel
            ? label.Span.Start.Offset
            : LineEndOffset(label.Span.Start.Line - 1);
        int endOffset = endNode < Nodes.Count
            ? Nodes[endNode].Span.Start.Offset
            : Text.Length;
        if (endOffset < startOffset)
            endOffset = startOffset;
        return Text[startOffset..endOffset];
    }

    /// <summary>
    /// Excludes the defining label. Global blocks include local labels, while local blocks stop at the
    /// next label.
    /// </summary>
    public IReadOnlyList<AssemblyNode> GetLabelBlockNodes(string name)
    {
        AssemblyLabel label = RequireUniqueLabel(name);
        int endNode = FindLabelBlockEnd(label);
        return Nodes
            .Skip(label.NodeIndex + 1)
            .Take(endNode - label.NodeIndex - 1)
            .ToArray();
    }

    /// <summary>
    /// Only active labels participate in uniqueness and block boundaries. Inactive nodes are omitted.
    /// </summary>
    public IReadOnlyList<AssemblyNode> GetActiveLabelBlockNodes(string name)
    {
        AssemblyLabel[] labels = GetLabels(name).Where(label => label.IsActive).ToArray();
        if (labels.Length != 1)
            throw new AssemblySourceException($"{RelativePath}: active label '{name}' " +
                (labels.Length == 0 ? "was not found." : "is ambiguous at " + string.Join(", ", labels.Select(label => label.Span.Start)) + "."));
        AssemblyLabel label = labels[0];
        int endNode = FindLabelBlockEnd(label, activeOnly: true);
        return Nodes.Skip(label.NodeIndex + 1).Take(endNode - label.NodeIndex - 1)
            .Where(node => node.IsActive).ToArray();
    }

    /// <summary>Yields nodes starting in [start, end) in source order, including multiple nodes on one line.</summary>
    public IEnumerable<AssemblyNode> GetNodesInRange(int start, int end)
    {
        if (start < 0 || end < start || end > Text.Length)
            throw new AssemblySourceException($"{RelativePath}: invalid source range [{start}, {end}).");
        int lower = 0;
        int upper = Nodes.Count;
        while (lower < upper)
        {
            int middle = lower + (upper - lower) / 2;
            if (Nodes[middle].Span.Start.Offset < start)
                lower = middle + 1;
            else
                upper = middle;
        }
        for (int index = lower; index < Nodes.Count && Nodes[index].Span.Start.Offset < end; index++)
            yield return Nodes[index];
    }

    /// <summary>Matches active node code case-insensitively. Occurrences start at zero and a miss returns -1.</summary>
    public int FindSourceLine(int start, int end, string pattern, int occurrence = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(occurrence);
        var expression = new Regex(pattern, RegexOptions.IgnoreCase);
        foreach (AssemblyNode node in GetNodesInRange(start, end))
        {
            if (node.IsActive && expression.IsMatch(node.Code) && occurrence-- == 0)
                return node.Span.Start.Line;
        }
        return -1;
    }

    /// <summary>Filters active data after resolving the label across all branches.</summary>
    public IReadOnlyList<AssemblyNode> GetDataDirectives(string label)
    {
        return GetLabelBlockNodes(label)
            .Where(node => node.Kind == AssemblyNodeKind.Data && node.IsActive)
            .ToArray();
    }

    public IReadOnlyList<AssemblyConstant> GetConstants(string name) =>
        _constants.TryGetValue(name, out IReadOnlyList<AssemblyConstant>? constants)
            ? constants
            : Array.Empty<AssemblyConstant>();

    private int FindLabelBlockEnd(AssemblyLabel label, bool activeOnly = false)
    {
        for (int index = label.NodeIndex + 1; index < Nodes.Count; index++)
        {
            AssemblyNode node = Nodes[index];
            if (node.Kind != AssemblyNodeKind.Label || activeOnly && !node.IsActive)
                continue;

            bool nextIsLocal = IsLocalLabel(node.Name);
            if (label.IsLocal || !nextIsLocal)
                return index;
        }
        return Nodes.Count;
    }

    private int LineEndOffset(int zeroBasedLine)
    {
        if (zeroBasedLine + 1 < _lineStarts.Length)
            return _lineStarts[zeroBasedLine + 1];
        return Text.Length;
    }

    internal static bool IsLocalLabel(string name) =>
        name.StartsWith('@') ||
        name.StartsWith('.') ||
        name.All(character => character is '+' or '-');
}

/// <summary>Reports violations of source path, label or range constraints to import stages.</summary>
public sealed class AssemblySourceException : Exception
{
    public AssemblySourceException(string message)
        : base(message)
    {
    }
}
