namespace Oracle.Core;

internal readonly record struct GashaSpot(byte Id, byte X, byte Y)
{
    internal byte Tile => (byte)((Y & 0xf0) | X >> 4);
    internal bool CanReach(WalkingPosition position, byte facing) => AButtonReach.Contains(position, facing, X, Y, 10, 10);
}

/// <summary>Owns the planting interaction from the soil prompt through the accepted plot.</summary>
internal sealed class GashaPlanting(NativeChoicePrompt choice, NativeTextbox noSeeds)
{
    private GashaSpot? _pending;

    internal NativeTextbox? Text => _pending is not null ? choice.Introduction : noSeeds.IsOpen ? noSeeds : null;
    internal NativeChoicePrompt? Prompt => _pending is not null ? choice : null;
    internal bool HoldsControl => _pending is not null || noSeeds.IsOpen;

    internal void EnterRoom() => _pending = null;

    internal void Open(GashaSpot plot, bool hasSeed)
    {
        if (!hasSeed)
        {
            noSeeds.Open();
            return;
        }

        choice.Open();
        _pending = plot;
    }

    internal GashaSpot? Tick(byte pressed, int frame)
    {
        if (_pending is not { } plot)
        {
            noSeeds.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            return null;
        }

        if (choice.Tick(pressed, frame) is not bool accepted)
            return null;
        _pending = null;
        return accepted ? plot : null;
    }
}
