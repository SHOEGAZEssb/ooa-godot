namespace Oracle.Core;

/// <summary>Ordinary fixed Pols Voice hops and contact, driven by imported positions.</summary>
public sealed class PolsVoice(WalkingPosition position, ActorMotion motion, byte roomSlot)
{
    private static readonly BodyContact Body = new(6, 6, 0xfc, 0x22, 0x0f);
    private readonly EnemyDamageResponse _damage = new(3, roomSlot);

    public WalkingPosition Position { get; private set; } = position;
    public short Z { get; private set; }
    public short VerticalSpeed { get; private set; }
    public byte State { get; private set; }
    public byte Timer { get; private set; }
    public byte Angle { get; private set; }
    public bool HighHop { get; private set; }
    public bool Visible => State != 0 && Defeat.Age < 0;
    public int Health => _damage.Health;
    public EnemyDefeatPuff Defeat => _damage.Defeat;

    internal void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        var at = Position;
        if (_damage.Advance(ref at, motion, collision, grounded: true))
        {
            Position = at;
            return;
        }

        switch (State)
        {
            case 0:
                random.Next(); // Shared native enemy initialization.
                (State, Timer) = (8, (byte)((random.Next().Output & 0x3f) + 1));
                break;
            case 8:
                if (--Timer != 0)
                    break;
                var (_, high, low) = random.Next();
                HighHop = (high & 0x0f) == 0;
                Angle = HighHop
                    ? (byte)((ContactGeometry.AngleToward(Position, target, motion.ContactAngles) + 2) & 0x1c)
                    : (byte)(low & 0x1c);
                (State, VerticalSpeed) = (9, (short)(HighHop ? -0x180 : -0x128));
                break;
            case 9:
                Position = motion.MoveWithSideProbes(Position, Angle, (byte)(HighHop ? 0x1e : 0x14),
                    collision, holesAreWalls: true, out _);
                (Z, VerticalSpeed) = ObjectElevation.Advance(Z, VerticalSpeed, 0x0c);
                if (Z == 0)
                    (State, Timer) = (8, 32);
                break;
        }
    }

    internal void ResolveCombat(WalkingPosition target, LinkVitality link, BombBlast? blast)
    {
        if (!Visible || Health == 0)
            return;

        if (blast is { } explosion && _damage.TryBlast(explosion, Position, Body, Z, motion.ContactAngles))
            return;

        if (link.CanBeHit && ContactGeometry.OverlapsHeight(Z >> 8, 0) &&
            Body.Hit(Position, target, motion.ContactAngles) is { } hit && link.QueueHit(hit))
            _damage.ContactLanded();
    }
}
