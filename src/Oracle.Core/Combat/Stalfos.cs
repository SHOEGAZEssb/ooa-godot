namespace Oracle.Core;

/// <summary>Ordinary ground Stalfos: choose a heading, walk for the native interval, and reflect off obstacles.</summary>
public sealed class Stalfos(PositionedEnemyPlacement placement, ActorMotion motion, byte roomSlot = 0)
{
    public PositionedEnemyPlacement Placement { get; } = placement;
    public WalkingPosition Position { get; private set; } = placement.Position;
    public byte State { get; private set; }
    public byte Timer { get; private set; }
    public byte Angle { get; private set; }
    private readonly EnemyDamageResponse _hurt = new(2, roomSlot);
    public int Health => _hurt.Health;
    public int Protection => _hurt.Protection;
    public int KnockbackTicks => _hurt.KnockbackTicks;
    public int KnockbackAngle => _hurt.KnockbackAngle;
    public EnemyDefeatPuff Defeat => _hurt.Defeat;
    public bool Visible => State != 0 && Defeat.Age < 0;
    private bool CanContact => Visible && Health > 0;
    private int _animationAge;
    public int Pose => (_animationAge >> 2) & 1;
    public int PoseRemaining => 4 - (_animationAge & 3);

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition target)
    {
        if (!CanContact || !link.CanBeHit || profile.Hit(Position, target, motion.ContactAngles) is not { } hit || !link.QueueHit(hit))
            return false;
        _hurt.ContactLanded();
        return true;
    }

    internal bool TrySword(SwordBlade blade, WalkingPosition link, BodyContact body)
        => CanContact && _hurt.TryStrike(blade, Position, link, body, motion.ContactAngles);

    public void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        var position = Position;
        if (_hurt.Advance(ref position, motion, collision, grounded: true))
        {
            Position = position;
            return;
        }

        switch (State)
        {
            case 0:
                random.Next(); // Native enemy initialization seeds the actor.
                State = 8;
                break;
            case 8:
                random.Next(); // Ordinary Stalfos cannot take the projectile branch.
                var (roll, high, low) = random.Next();
                Timer = (byte)(0x20 + (roll & 0x30));
                Angle = (low & 15) == 1
                    ? ContactGeometry.AngleToward(Position, target, motion.ContactAngles)
                    : (byte)(high & 31);
                _animationAge = 0;
                State = 9;
                break;
            case 9:
                if (--Timer == 0)
                    State = 8;
                (Position, Angle) = motion.BounceAndWalk(Position, Angle, collision);
                _animationAge++;
                break;
        }
    }
}
