namespace Oracle.Core;

/// <summary>Script-admitted enemy positions, separate from ordinary room-load placement.</summary>
public sealed record ScriptedEncounter(byte Group, byte Room, PositionedEnemyPlacement[] Actors,
    EncounterDialogueRecipe? Dialogue = null, EncounterAftermathRecipe? Aftermath = null,
    RoomDepartureRecipe? Departure = null, EncounterOpeningRecipe? Opening = null, EncounterObserverRecipe? Observer = null);

/// <summary>Common arrow-Moblin and shrouded-Stalfos cardinal movement and attack selection.</summary>
public sealed class CardinalArcher(PositionedEnemyPlacement placement, ActorMotion motion, byte roomSlot = 0)
{
    private readonly EnemyDamageResponse _hurt = new(2, roomSlot);
    private int _animationAge;
    public PositionedEnemyPlacement Placement { get; } = placement;
    public WalkingPosition Position { get; private set; } = placement.Position;
    public byte State { get; private set; }
    public byte Timer { get; private set; }
    public byte Angle { get; private set; }
    public int Facing => Angle >> 3;
    public int Pose => (_animationAge / 12) & 1;
    public int PoseRemaining => 12 - _animationAge % 12;
    public int Decisions { get; private set; }
    public bool ArrowRequested { get; private set; }
    public bool Visible => State != 0 && Defeat.Age < 0;
    public int Health => _hurt.Health;
    public int Protection => _hurt.Protection;
    public int KnockbackTicks => _hurt.KnockbackTicks;
    public int KnockbackAngle => _hurt.KnockbackAngle;
    public EnemyDefeatPuff Defeat => _hurt.Defeat;

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition target)
    {
        if (!Visible || Health == 0 || !link.CanBeHit ||
            profile.Hit(Position, target, motion.ContactAngles) is not { } hit || !link.QueueHit(hit))
            return false;
        _hurt.ContactLanded();
        return true;
    }

    internal bool TrySword(SwordBlade blade, WalkingPosition link, BodyContact body)
        => Visible && _hurt.TryStrike(blade, Position, link, body, motion.ContactAngles);

    public void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        ArrowRequested = false;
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
                BeginWalk(random);
                break;
            case 8:
                if (--Timer != 0)
                {
                    Position = motion.WalkUntilBlocked(Position, Angle, collision, out var progressed);
                    if (progressed)
                    {
                        _animationAge++;
                        break;
                    }
                }
                (State, Timer) = (9, 8);
                _animationAge++;
                break;
            case 9:
                if (--Timer != 0)
                    break;
                BeginWalk(random);
                var targetCardinal = (ContactGeometry.AngleToward(Position, target, motion.ContactAngles) + 4) & 0x18;
                ArrowRequested = (++Decisions & 1) != 0 && Angle == targetCardinal;
                break;
        }
    }

    private void BeginWalk(OracleRandom random)
    {
        var next = (byte)(random.Next().Output & 0x18);
        if (State == 0 || Angle != next)
            _animationAge = 0;
        Angle = next;
        Timer = (byte)(0x30 + (random.Next().Output & 0x3f));
        State = 8;
    }
}
