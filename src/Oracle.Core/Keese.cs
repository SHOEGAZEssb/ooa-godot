namespace Oracle.Core;

/// <summary>A common Keese's rest, flight and deceleration; the room owns actor order and RNG.</summary>
public sealed class Keese(WalkingPosition spawn, FlyingMotion flight)
{
    private int _speed;
    private bool _justStruck;
    public int Health { get; private set; } = 1;
    public int Protection { get; private set; }
    public int KnockbackAngle { get; private set; }
    public int KnockbackTicks { get; private set; }
    public EnemyDefeatPuff Defeat { get; } = new();
    public bool CanContact => State != 0 && Health > 0;
    public bool Visible => State != 0 && Defeat.Age < 0;

    internal bool TrySword(SwordBlade blade, WalkingPosition link, BodyContact body)
    {
        if (!CanContact || blade.Damage == 0 || !ContactGeometry.Overlaps(Position, blade.Center,
            body.RadiusY + blade.RadiusY, body.RadiusX + blade.RadiusX))
            return false;

        Health = Math.Max(0, Health - (256 - blade.Damage));
        Protection = 16;
        KnockbackTicks = 8;
        KnockbackAngle = ContactGeometry.AngleToward(Position, link, flight.ContactAngles) ^ 16;
        _justStruck = true;
        return true;
    }
    public WalkingPosition Position { get; private set; } = spawn;
    public int State { get; private set; }
    public int Angle { get; private set; }
    public int Timer { get; private set; }
    public int AnimationUpdates { get; private set; }
    public int Pose => State < 9 || (AnimationUpdates & 7) >= 4 ? 0 : 1;
    public int PoseTimer => State < 9 ? 127 : 4 - (AnimationUpdates & 3);

    public void Tick(OracleRandom random, int frame, ReadOnlySpan<byte> collision)
    {
        if (Health == 0)
        {
            if (_justStruck)
                _justStruck = false;
            else if (KnockbackTicks > 0)
            {
                Position = flight.Recoil(Position, KnockbackAngle);
                KnockbackTicks--;
            }
            else
                Defeat.Advance();
            Protection = Math.Max(0, Protection - 1);
            return;
        }

        switch (State)
        {
            case 0:
                random.Next(); // The native enemy initializer advances the room stream once.
                State = 8;
                Timer = 32;
                break;
            case 8:
                if (--Timer != 0)
                    break;
                var launch = random.Next();
                State = 9;
                Angle = launch.High & 31;
                _speed = 3;
                Timer = 192 + (launch.Low & 63);
                AnimationUpdates = 1;
                break;
            case 9:
                (Position, Angle) = flight.Advance(Position, Angle, _speed, collision);
                AnimationUpdates++;
                if ((frame & 1) != 0)
                    break;
                if (--Timer == 0)
                {
                    State = 10;
                    break;
                }
                var turn = random.Next();
                if ((turn.High & 15) == 0)
                    Angle = turn.Low & 31;
                break;
            case 10:
                if (Timer < 104)
                    (Position, Angle) = flight.Advance(Position, Angle, _speed, collision);
                ReadOnlySpan<byte> deceleration = [3, 2, 1, 1, 0, 0, 0, 0];
                ReadOnlySpan<byte> animationMask = [0, 0, 1, 1, 3, 3, 7, 0];
                if ((Timer & 15) == 0)
                    _speed = deceleration[Timer >> 4];
                if ((frame & animationMask[Timer >> 4]) == 0)
                    AnimationUpdates++;
                if (++Timer != 127)
                    break;
                State = 8;
                Timer = 32 + (random.Next().Output & 127);
                AnimationUpdates = 0;
                break;
        }
    }
}
