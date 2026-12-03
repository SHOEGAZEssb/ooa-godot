namespace Oracle.Core;

/// <summary>A common Keese's rest, flight and deceleration; the room owns actor order and RNG.</summary>
public sealed class Keese(WalkingPosition spawn, ActorMotion flight, byte roomSlot = 0)
{
    private int _speed;
    private readonly EnemyDamageResponse _hurt = new(1, roomSlot);
    public byte RoomSlot => roomSlot;
    public int Health => _hurt.Health;
    public int Protection => _hurt.Protection;
    public int KnockbackAngle => _hurt.KnockbackAngle;
    public int KnockbackTicks => _hurt.KnockbackTicks;
    public EnemyDefeatPuff Defeat => _hurt.Defeat;
    public bool CanContact => State != 0 && Health > 0;
    public bool Visible => State != 0 && Defeat.Age < 0;

    internal bool TrySword(SwordBlade blade, WalkingPosition link, BodyContact body)
        => CanContact && _hurt.TryStrike(blade, Position, link, body, flight.ContactAngles);

    public WalkingPosition Position { get; private set; } = spawn;
    public int State { get; private set; }
    public int Angle { get; private set; }
    public int Timer { get; private set; }
    public int AnimationUpdates { get; private set; }
    public int Pose => State < 9 || (AnimationUpdates & 7) >= 4 ? 0 : 1;
    public int PoseTimer => State < 9 ? 127 : 4 - (AnimationUpdates & 3);

    public void Tick(OracleRandom random, int frame, ReadOnlySpan<byte> collision)
    {
        var position = Position;
        if (_hurt.Advance(ref position, flight, collision, grounded: false))
        {
            Position = position;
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
