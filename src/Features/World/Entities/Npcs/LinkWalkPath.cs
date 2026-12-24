namespace Oracles;

// A physical native follower receives Link's final pose from the shared object tail.
internal interface INativeLinkFollower
{
    void UpdateFollowingLink(Player player);
}

// bank1.s checkUpdateFollowingLinkObject. A turn in place consumes a path entry,
// but idle updates do not. The follower takes the entry Link just overwrote.
internal sealed class LinkWalkPath
{
    internal readonly record struct Entry(Vector2I Direction, Vector2 Position);
    private readonly Entry[] _entries = new Entry[16];
    internal int Index { get; private set; }

    internal void Reset(Vector2I direction, Vector2 position)
    {
        Array.Fill(_entries, new Entry(direction, OracleObjectMath.ToPixelPosition(position)));
        Index = 0;
    }

    internal bool Advance(Vector2I direction, Vector2 position, out Entry previous)
    {
        var current = new Entry(direction, OracleObjectMath.ToPixelPosition(position));
        previous = _entries[Index];
        if (previous == current) return false;
        Index = (Index + 1) % _entries.Length;
        previous = _entries[Index];
        _entries[Index] = current;
        return true;
    }

    internal void Translate(Vector2 offset)
    {
        for (int i = 0; i < _entries.Length; i++)
            _entries[i] = _entries[i] with { Position = _entries[i].Position + offset };
    }

    // resetFollowingLinkObjectPosition builds the path backwards from the new edge.
    internal Vector2 ResetAfterScroll(Vector2I direction, Vector2 linkPosition)
    {
        Vector2 position = OracleObjectMath.ToPixelPosition(linkPosition);
        Index = _entries.Length - 1;
        for (int i = Index; i >= 0; i--)
        {
            position -= (Vector2)direction;
            _entries[i] = new(direction, position);
        }
        return position;
    }
}
