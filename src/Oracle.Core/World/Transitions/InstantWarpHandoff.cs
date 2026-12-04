namespace Oracle.Core;

/// <summary>An instant source relinquishes the current room one update before loading the destination.</summary>
internal struct InstantWarpHandoff
{
    private bool _handedOff;

    /// <summary>Advance the handoff and report whether the destination can load.</summary>
    internal bool Advance()
    {
        if (_handedOff)
            return true;
        _handedOff = true;
        return false;
    }
}
