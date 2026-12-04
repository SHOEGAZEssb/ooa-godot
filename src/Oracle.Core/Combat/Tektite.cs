namespace Oracle.Core;

/// <summary>Native ordinary Tektite stand, crouch and angled leap phases.</summary>
public sealed class Tektite(WalkingPosition start, byte subtype, TektiteResources resources, ActorMotion motion, byte placementBit = 0)
{
    private readonly EnemyDamageResponse _damage = new(resources.Health(subtype), placementBit);
    private readonly BodyContact _body = resources.Body(subtype);

    public WalkingPosition Position { get; private set; } = start;
    public byte State { get; private set; }
    public byte Timer { get; private set; }
    public byte CrouchTimer { get; private set; }
    public byte Angle { get; private set; }
    public short Z { get; private set; }
    public short VerticalSpeed { get; private set; }
    public byte Gravity { get; private set; }
    public byte AnimationTimer { get; private set; } = 15;
    public byte AnimationParameter { get; private set; }
    public bool ExtendedPose { get; private set; }
    public byte Visibility { get; private set; }
    public byte Subtype { get; } = subtype;
    public byte RestTime => (byte)((Subtype & 1) == 0 ? 90 : 45);
    public bool Visible => State != 0 && Defeat.Age < 0;
    public int Health => _damage.Health;
    public EnemyDefeatPuff Defeat => _damage.Defeat;

    internal LinkHit? ContactWith(WalkingPosition target)
        => Visible && Health > 0 && ContactGeometry.OverlapsHeight(Z >> 8, 0)
            ? _body.Hit(Position, target, motion.ContactAngles) : null;

    internal bool TrySword(SwordBlade blade, WalkingPosition target)
        => Visible && _damage.TryStrike(blade, Position, target, _body, motion.ContactAngles, Z >> 8);


    internal void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        var position = Position;
        if (_damage.Advance(ref position, motion, collision, grounded: true))
        {
            Position = position;
            return;
        }

        switch (State)
        {
            case 0:
                random.Next(); // The native enemy initializer seeds each object before its first state.
                (State, Timer, Visibility) = (8, (byte)(1 + (random.Next().Output & 127)), 0xc2);
                return;
            case 8:
                if (--Timer != 0)
                    AdvanceIdlePose();
                else
                {
                    (State, Timer, CrouchTimer) = (9, RollRest(random), 24);
                    SetPose(127, extended: false);
                }
                return;
            case 9:
                if (--CrouchTimer == 0)
                {
                    State = 10;
                    SetPose(127, extended: true);
                }
                return;
            case 10:
                var big = (random.Next().Output & 7) == 0;
                (State, VerticalSpeed, Gravity, Visibility) = (11, (short)(big ? -384 : -342), (byte)(big ? 12 : 14), 0xc1);
                Angle = ContactGeometry.AngleToward(Position, target, motion.ContactAngles);
                return;
            case 11:
                Angle = (byte)motion.ReflectBoundary(Position, Angle, collision);
                (Z, VerticalSpeed) = ObjectElevation.Advance(Z, VerticalSpeed, Gravity);
                if (Z != 0)
                {
                    Position = motion.StepWithWalls(Position, Angle, resources.Step(Position, Angle),
                        collision, holesAreWalls: false, out _);
                }
                else
                {
                    (State, Timer, Visibility) = (8, RollRest(random), 0xc2);
                    SetPose(15, extended: false);
                }
                return;
        }
    }

    private byte RollRest(OracleRandom random) => (byte)(RestTime + (random.Next().Output & 127));

    private void SetPose(byte timer, bool extended)
        => (AnimationTimer, AnimationParameter, ExtendedPose) = (timer, 0, extended);

    private void AdvanceIdlePose()
    {
        if (--AnimationTimer != 0)
            return;
        (AnimationTimer, AnimationParameter, ExtendedPose) = AnimationParameter switch
        {
            0 => ((byte)1, (byte)1, false),
            1 => ((byte)16, (byte)0xff, true),
            _ => ((byte)15, (byte)0, false),
        };
    }
}
