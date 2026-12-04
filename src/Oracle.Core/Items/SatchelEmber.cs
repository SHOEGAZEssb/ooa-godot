namespace Oracle.Core;

/// <summary>One ordinary thrown seed, with native flight, delayed torch contact and flame.</summary>
public sealed class SatchelEmber
{
    private readonly EmberSeedRules _rules;
    private readonly SatchelSeedFlight _flight;
    private byte? _target;
    private int _flameAge;
    public WalkingPosition Position => _flight.Position;
    public short Z => _flight.Z;
    public byte State { get; private set; } = 1;
    public bool Burning => State == 3;
    internal bool Landed { get; private set; }
    internal bool Visible => State != 0;

    internal SatchelEmber(WalkingPosition link, int facing, EmberSeedRules rules, ActorMotion motion)
    {
        _rules = rules;
        _flight = new(link, facing, rules, motion);
    }

    internal void Scan(RoomTorches? torches) => _target = torches?.FindContact(Position, Z, _rules);

    internal void Tick(RoomTorches? torches)
    {
        if (Burning)
        {
            if (++_flameAge == 4)
                State = 0;
            else if (Z != 0)
                _flight.Fall();
            return;
        }

        // The native collision pass queues a hit for the following item and part updates.
        if (_target is byte target)
        {
            torches?.Ignite(target);
            State = 3;
            return;
        }

        _flight.Advance();
        if (Z == 0)
        {
            Landed = true;
            State = 3;
        }
        else
            Scan(torches);
    }

}
