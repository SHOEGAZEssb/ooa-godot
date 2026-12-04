namespace Oracle.Core;

/// <summary>Ordinary red ground Octorok movement and attack decisions in the native enemy update order.</summary>
public sealed class GroundOctorok(WalkingPosition position, ActorMotion motion, byte roomSlot = 0)
{
    private static ReadOnlySpan<byte> WaitLengths => [30, 45, 60, 75, 45, 60, 75, 90];
    private static ReadOnlySpan<byte> WalkLengths => [25, 33, 41, 49];

    private static readonly BodyContact Body = new(6, 6, 0xfe, 0x22, 0x0f);
    private readonly EnemyDamageResponse _hurt = new(2, roomSlot);

    public int Health => _hurt.Health;
    public int Protection => _hurt.Protection;
    public EnemyDefeatPuff Defeat => _hurt.Defeat;
    public bool Visible => State != 0 && Defeat.Age < 0;
    public WalkingPosition Position { get; private set; } = position;
    public byte State { get; private set; }
    public byte Timer { get; private set; }
    public byte WalkTimer { get; private set; }
    public byte Angle { get; private set; }
    public int Facing => Angle >> 3;
    public int Pose { get; private set; }
    public int PoseRemaining { get; private set; } = 8;
    public bool StoneRequested { get; private set; }

    internal void ResolveCombat(SwordBlade blade, WalkingPosition target, LinkVitality link)
    {
        if (!Visible || Health == 0 || blade.Damage != 0 && _hurt.TryStrike(blade, Position, target, Body, motion.ContactAngles))
            return;
        if (link.CanBeHit && Body.Hit(Position, target, motion.ContactAngles) is { } hit && link.QueueHit(hit))
            _hurt.ContactLanded();
    }

    internal void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        StoneRequested = false;
        var at = Position;
        if (_hurt.Advance(ref at, motion, collision, grounded: true))
        {
            Position = at;
            return;
        }
        switch (State)
        {
            case 0:
            {
                random.Next(); // The shared enemy initializer runs before the species code.
                var (output, high, low) = random.Next();
                Timer = WaitLengths[output & 7];
                SetAngle(high & 0x18);
                WalkTimer = WalkLengths[low & 3];
                State = 0x0a;
                break;
            }
            case 8:
            {
                var choice = random.Next().Output & 7;
                if (choice == 0)
                    (State, Timer) = (0x0b, 16);
                else
                    (State, Timer) = (9, WaitLengths[choice]);
                break;
            }
            case 9:
            {
                if (--Timer != 0)
                    break;
                var (output, high, low) = random.Next();
                WalkTimer = WalkLengths[output & 3];
                SetAngle((high & 3) == 0 ? (ContactGeometry.AngleToward(Position, target, motion.ContactAngles) + 4) & 0x18 : low & 0x18);
                State = 0x0a;
                break;
            }
            case 0x0a:
                if (--WalkTimer == 0)
                {
                    State = 8;
                    break;
                }
                Position = motion.WalkTopDownUntilBlocked(Position, Angle, collision, out var progressed);
                if (!progressed)
                    SetAngle(random.Next().Output & 0x18);
                if (--PoseRemaining == 0)
                    (Pose, PoseRemaining) = (Pose ^ 1, 8);
                break;
            case 0x0b:
                if (--Timer != 0)
                    break;
                (State, Timer) = (9, 32);
                StoneRequested = true;
                break;
        }
    }

    private void SetAngle(int value)
    {
        if (Angle == value)
            return;
        Angle = (byte)value;
        (Pose, PoseRemaining) = (0, 8);
    }
}
