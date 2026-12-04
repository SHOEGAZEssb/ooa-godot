namespace Oracle.Core;

/// <summary>A depleted tree regrows after visiting eight distinct other eligible screens.</summary>
internal sealed class SeedTreeGrowth
{
    private readonly Dictionary<byte, (LayoutAddress Address, HashSet<byte> Visited)> _spent = [];

    internal bool IsRipe(byte index) => !_spent.ContainsKey(index);

    internal void Exhaust(byte index, LayoutAddress address) => _spent.TryAdd(index, (address, []));

    internal void Enter(LayoutAddress address, bool eligible)
    {
        if (!eligible)
            return;
        byte? refreshed = null;
        foreach (var (index, (owner, visited)) in _spent)
            if (owner == address)
            {
                if (visited.Count == 8)
                    refreshed = index;
                else
                    visited.Clear();
            }
            else if (visited.Count < 8 && address.Index != 0)
                visited.Add(address.Index);
        if (refreshed is byte tree)
            _spent.Remove(tree);
    }
}
