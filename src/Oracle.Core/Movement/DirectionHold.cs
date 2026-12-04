namespace Oracle.Core;

/// <summary>Consecutive pressure on one face; a released or changed direction resets the count.</summary>
internal struct DirectionHold(int updates)
{
    private ScreenEdge? _direction;
    private int _held;

    internal bool Advance(ScreenEdge? direction)
    {
        _held = direction is null ? 0 : direction == _direction ? _held + 1 : 1;
        _direction = direction;
        return _held == updates;
    }

    internal void Reset() => (_direction, _held) = (null, 0);
}
