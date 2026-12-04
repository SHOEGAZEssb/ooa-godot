namespace Oracle.Core;

/// <summary>Common native launch offset, cardinal motion, and elevation of a thrown satchel seed.</summary>
internal sealed class SatchelSeedFlight
{
    private readonly EmberSeedRules _rules;
    private readonly ActorMotion _motion;
    private readonly byte _angle;
    private short _verticalSpeed;
    internal WalkingPosition Position { get; private set; }
    internal short Z { get; private set; }

    internal SatchelSeedFlight(WalkingPosition link, int facing, EmberSeedRules rules, ActorMotion motion)
    {
        (_rules, _motion, _angle) = (rules, motion, (byte)(facing << 3));
        (Position, Z) = rules.Launch(link, facing);
        _verticalSpeed = rules.LaunchVerticalSpeed;
    }

    internal void Advance()
    {
        Position = _motion.Step(Position, _angle, speed: 3);
        Fall();
    }

    internal void Fall() => (Z, _verticalSpeed) = ObjectElevation.Advance(Z, _verticalSpeed, _rules.Gravity);
}
