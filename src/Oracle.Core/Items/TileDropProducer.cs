namespace Oracle.Core;

/// <summary>The part request created when a native item-drop producer's tile changes.</summary>
public readonly record struct TileProducedDrop(byte Kind, WalkingPosition Position);

/// <summary>Native fixed object $59. Its admission, update, and item-part allocation are separate.</summary>
public sealed class TileDropProducer(byte kind, WalkingPosition position, byte roomSlot)
{
    private byte? _originalMetatile;

    public byte Kind { get; } = kind;
    public WalkingPosition Position { get; } = position;
    public byte RoomSlot { get; } = roomSlot;
    public int Cell => ((Position.Y >> 8) & 0xf0) | (Position.X >> 12);
    public bool Removed { get; private set; }
    public bool RememberDefeat { get; private set; }

    internal void Initialize(OracleRandom random, byte metatile)
    {
        if (_originalMetatile is null)
        {
            random.Next();
            _originalMetatile = metatile;
        }
    }

    /// <summary>Try to create the drop; a full part pool leaves the producer pending for the next update.</summary>
    internal void Tick(OracleRandom random, byte metatile, Func<byte, bool> available,
        Func<TileProducedDrop, bool> allocate)
    {
        if (Removed)
            return;
        Initialize(random, metatile);
        if (_originalMetatile == metatile)
            return;
        if (!available(Kind))
        {
            Removed = true;
            return;
        }
        if (allocate(new(Kind, Position)))
            RememberDefeat = Removed = true;
    }
}
