namespace Oracle.Core;

/// <summary>One ordinary thrown seed, with native flight, delayed torch contact and flame.</summary>
public sealed class SatchelEmber
{
    private readonly EmberSeedRules _rules;
    private readonly ActorMotion _motion;
    private readonly byte _angle;
    private short _verticalSpeed;
    private byte? _target;
    private int _flameAge;
    public WalkingPosition Position { get; private set; }
    public short Z { get; private set; }
    public byte State { get; private set; } = 1;
    public bool Burning => State == 3;
    internal bool Visible => State != 0;

    internal SatchelEmber(WalkingPosition link, int facing, EmberSeedRules rules, ActorMotion motion)
    {
        _rules = rules;
        _motion = motion;
        _angle = (byte)(facing << 3);
        (Position, Z) = rules.Launch(link, facing);
        _verticalSpeed = rules.LaunchVerticalSpeed;
    }

    internal void Scan(RoomTorches? torches) => _target = torches?.FindContact(Position, Z, _rules);

    internal void Tick(RoomTorches? torches)
    {
        if (Burning)
        {
            if (++_flameAge == 4)
                State = 0;
            else if (Z != 0)
                AdvanceHeight();
            return;
        }

        // The native collision pass queues a hit for the following item and part updates.
        if (_target is byte target)
        {
            torches?.Ignite(target);
            State = 3;
            return;
        }

        Position = _motion.Step(Position, _angle, speed: 3); // Native SPEED_c0.
        AdvanceHeight();
        if (Z == 0)
            State = 3;
        else
            Scan(torches);
    }

    private void AdvanceHeight() => (Z, _verticalSpeed) = ObjectElevation.Advance(Z, _verticalSpeed, _rules.Gravity);
}
