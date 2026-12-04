namespace Oracle.Core;

/// <summary>Ordinary Mystery Seed flight and the effect used on native owl targets.</summary>
public sealed class SatchelMystery
{
    private readonly SatchelSeedFlight _flight;
    private OwlStatue? _target;
    private int _flash;
    public WalkingPosition Position => _flight.Position;
    public short Z => _flight.Z;
    public byte State { get; private set; } = 1;

    internal SatchelMystery(WalkingPosition link, int facing, EmberSeedRules rules, ActorMotion motion)
        => _flight = new(link, facing, rules, motion);

    internal void Scan(IEnumerable<OwlStatue> owls) => _target = owls.FirstOrDefault(owl => owl.Intersects(Position, Z));

    internal void Tick(IEnumerable<OwlStatue> owls)
    {
        if (State == 3)
        {
            if (++_flash == 9)
                State = 0;
            return;
        }
        if (_target is { } owl)
        {
            owl.Activate();
            State = 3;
            return;
        }
        _flight.Advance();
        if (Z == 0)
            State = 3;
        else
            Scan(owls);
    }
}
