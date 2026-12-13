namespace Oracles;

// direct callers may run twice per Godot frame. Consume each host edge once, even across dialogue pauses.
internal struct ComponentInputEdge
{
    private bool _observed;

    internal bool Read(bool justPressed)
    {
        if (Input.OriginalUpdateActive)
        {
            _observed = false;
            return justPressed;
        }
        bool result = justPressed && !_observed;
        _observed = justPressed;
        return result;
    }
}
