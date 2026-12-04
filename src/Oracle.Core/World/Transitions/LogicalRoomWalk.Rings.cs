namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, RingCounterVisit?>? _ringCounter;

    public RingCollection RingCollection { get; } = new();
    public RingBox RingBox { get; } = new();
    public RingCounterVisit? RingCounter { get; private set; }

    /// <summary>Bind the ring service at whichever rooms contain its original interaction record.</summary>
    public void EnableRingCounter(RoomObjectCatalog objects, byte mode = 0)
    {
        _ringCounter = room => RingCounterVisit.Admit(objects.Select(room.Address.Group, room.Address.Index, mode),
            Rings, RingCollection, RingBox, _wallet, flag => _storyFlags.Add(flag));
        EnterRingCounter();
    }

    /// <summary>Seed a returning customer's ordinary first or duplicate appraisal.</summary>
    public void SeedRingAppraisal(bool duplicate)
    {
        if (_frame != 0 || RingCounter is null)
            throw new InvalidOperationException("The ring fixture needs a fresh visit to a ring counter.");
        _storyFlags.Add(RingCounterVisit.IntroducedFlag);
        RingBox.Grant();
        Rings.Grant(0x2c);
        if (duplicate)
            RingCollection.Add(0x2c);
        _wallet.Load(40);
    }

    /// <summary>Seed a collected, carried ring in a fresh diagnostic session.</summary>
    public void SeedFixtureRing(byte ring, bool worn = false)
    {
        if (_frame != 0 || RingBox.Level != 0)
            throw new InvalidOperationException("The ring fixture needs a new session and empty Ring Box.");
        RingCollection.Add(ring);
        RingBox.Grant();
        RingBox.Put(0, ring);
        if (worn)
            RingBox.Toggle(0);
    }

    private void EnterRingCounter() => RingCounter = Room.SideView ? null : _ringCounter?.Invoke(Room);

    private bool TickRingCounter(bool aPressed, bool textClosed)
    {
        if (RingCounter is not { } counter)
            return false;
        if (counter.Active)
            counter.Tick(Position, textClosed);
        else if (!aPressed || ControlsLocked || Vitality.Health == 0 || Vitality.Knockback != 0 ||
            !counter.TryTalk(Position, (byte)Facing, HasStoryFlag(RingCounterVisit.IntroducedFlag)))
            return false;
        (ControlsLocked, PoseAngle) = (true, 0xff);
        return true;
    }
}
