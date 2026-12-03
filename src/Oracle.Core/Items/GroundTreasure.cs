namespace Oracle.Core;

/// <summary>A native fixed-position treasure producer record.</summary>
public readonly record struct GroundTreasurePlacement(byte Group, byte Room, byte Y, byte X, byte Kind, byte Subtype)
{
    internal WalkingPosition Position => new((ushort)(X << 8), (ushort)(Y << 8));
}

/// <summary>Ordinary one-time ground treasure with native producer, initialization, and contact order.</summary>
public sealed class GroundTreasure(WalkingPosition position, byte initialFlags, Action grant)
{
    public const byte ItemObtained = 0x20;
    private int _producerUpdate;
    public WalkingPosition Position { get; } = position;
    public bool ProducerActive => _producerUpdate < 2;
    public byte State { get; private set; }
    public byte RoomFlags { get; private set; } = initialFlags;
    public bool TextRequested { get; private set; }
    public bool Visible => State is 1 or 2;

    public void Tick(WalkingPosition link)
    {
        if (_producerUpdate == 0)
        {
            _producerUpdate = 1;
            if ((RoomFlags & ItemObtained) == 0)
                State = 1;
            return;
        }

        _producerUpdate = 2;
        if (State == 3)
        {
            State = 0;
            return;
        }
        if (State == 1)
            State = 2;
        // Link and this treasure each have six-pixel radii.
        if (State != 2 || !ContactGeometry.Overlaps(Position, link, 12, 12))
            return;

        State = 3;
        grant();
        RoomFlags |= ItemObtained;
        TextRequested = true;
    }

    public void CloseText() => TextRequested = false;

    public void Reload()
    {
        State = 0;
        TextRequested = false;
        _producerUpdate = 0;
    }
}
