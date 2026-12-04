namespace Oracle.Core;

/// <summary>A depleted tree regrows after visiting eight distinct other eligible screens.</summary>
internal sealed class SeedTreeGrowth
{
    private readonly Dictionary<byte, (LayoutAddress Address, HashSet<byte> Visited)> _spent = [];

    internal bool IsRipe(byte index) => !_spent.ContainsKey(index);

    internal void Exhaust(byte index, LayoutAddress address) => _spent.TryAdd(index, (address, []));

    internal DepletedTree[] Snapshot() => _spent.OrderBy(entry => entry.Key)
        .Select(entry => new DepletedTree(entry.Key, entry.Value.Address, entry.Value.Visited.Order().ToArray())).ToArray();

    internal void Restore(IEnumerable<DepletedTree> trees)
    {
        var restored = new Dictionary<byte, (LayoutAddress Address, HashSet<byte> Visited)>();
        foreach (var tree in trees)
            if (tree.Room.Group >= 2 || tree.Visited.Length > 8 || tree.Visited.Contains((byte)0) ||
                tree.Visited.Distinct().Count() != tree.Visited.Length ||
                !restored.TryAdd(tree.Id, (tree.Room, tree.Visited.ToHashSet())))
                throw new InvalidDataException("Invalid saved seed tree growth.");
        _spent.Clear();
        foreach (var (id, tree) in restored)
            _spent.Add(id, tree);
    }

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

internal readonly record struct DepletedTree(byte Id, LayoutAddress Room, byte[] Visited);
