namespace Oracles.Importer;

/// <summary>Zero-based UTF-16 offset with one-based diagnostic line and column.</summary>
public readonly record struct SourcePosition(
    string Path,
    int Offset,
    int Line,
    int Column)
{
    public override string ToString() => $"{Path}:{Line}:{Column}";
}

/// <summary>Length counts UTF-16 code units starting at the source offset.</summary>
public readonly record struct SourceSpan(SourcePosition Start, int Length)
{
    public override string ToString() => $"{Start} (+{Length})";
}
