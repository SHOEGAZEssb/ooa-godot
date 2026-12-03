namespace Oracle.Core;

/// <summary>Physical layout-table address, after the game's logical room selection rules.</summary>
public readonly record struct LayoutAddress(byte Group, byte Index)
{
    public override string ToString() => $"${Group:x2}{Index:x2}";
}
