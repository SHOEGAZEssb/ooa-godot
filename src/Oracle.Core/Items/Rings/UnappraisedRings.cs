namespace Oracle.Core;

/// <summary>The native pouch of rings not yet appraised by Vasu.</summary>
public sealed class UnappraisedRings
{
    internal const int Capacity = 64;
    private readonly List<byte> _rings = [];

    public IReadOnlyList<byte> Rings => _rings;

    internal void Grant(byte ring)
    {
        if (ring >= Capacity)
            throw new ArgumentOutOfRangeException(nameof(ring));
        if (_rings.Count == Capacity)
        {
            var replace = _rings.GroupBy(id => id).OrderByDescending(group => group.Count())
                .ThenByDescending(group => group.Key).First().Key;
            _rings.RemoveAt(_rings.LastIndexOf(replace));
        }
        _rings.Add(ring);
    }

    internal void RemoveAt(int index) => _rings.RemoveAt(index);

    internal byte[] Snapshot() => [.. _rings];

    internal void Restore(ReadOnlySpan<byte> rings)
    {
        if (rings.Length > Capacity || rings.ContainsAnyExceptInRange((byte)0, (byte)(Capacity - 1)))
            throw new InvalidDataException("Invalid unappraised ring list.");
        _rings.Clear();
        _rings.AddRange(rings.ToArray());
    }
}
