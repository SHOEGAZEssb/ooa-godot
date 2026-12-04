namespace Oracle.Core;

/// <summary>A fixed spiked beetle with native charge and wooden shield reactions.</summary>
public sealed class SpikedBeetle(WalkingPosition position, ActorMotion motion, byte roomSlot)
{
    private static readonly BodyContact Body = new(6, 6, 0xfc, 0x22, 0x0f);
    private readonly EnemyDamageResponse _damage = new(2, roomSlot);
    private bool _flipQueued;
    private bool _bouncing;
    private byte _bounceAngle;

    public WalkingPosition Position { get; private set; } = position;
    public short Z { get; private set; }
    public short VerticalSpeed { get; private set; }
    public byte State { get; private set; }
    public byte Timer { get; private set; }
    public byte ChargeTimer { get; private set; }
    public byte Angle { get; private set; }
    public byte Speed { get; private set; }
    public byte AnimationTimer { get; private set; } = 16;
    public int Pose { get; private set; }
    public bool Flipped => State == 11;
    public bool Bouncing => _bouncing;
    public bool Visible => State != 0 && Defeat.Age < 0;
    public int Health => _damage.Health;
    internal int Protection => _damage.Protection;
    public EnemyDefeatPuff Defeat => _damage.Defeat;

    internal void ResolveCombat(SwordBlade blade, WalkingPosition target, LinkVitality link, ShieldGuard? shield)
    {
        if (!Visible || _damage.Health == 0 || !ContactGeometry.OverlapsHeight(Z >> 8, 0))
            return;

        if (blade.HitsActor(Position, Body.RadiusY, Body.RadiusX, Z >> 8))
        {
            if (Flipped)
            {
                if (!_bouncing && _damage.TryStrike(blade, Position, target, Body, motion.ContactAngles, Z >> 8))
                    return;
            }
            else if (_damage.Protection == 0)
            {
                _damage.Clash(angle: 0, ticks: 0, protection: 0xe4);
                return;
            }
        }

        if (!link.CanBeHit)
            return;
        if (!Flipped && shield is { } guard && guard.Blocks(Position, Body.RadiusY, Body.RadiusX))
        {
            var recoil = ContactGeometry.AngleToward(Position, guard.Center, motion.ContactAngles);
            _flipQueued = true;
            _bounceAngle = (byte)(recoil ^ 16);
            link.ApplyShieldRecoil(recoil, ticks: 19, protection: 15);
        }
        else if (Body.Hit(Position, target, motion.ContactAngles) is { } hit && link.QueueHit(hit))
            _damage.ContactLanded();
    }

    internal void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        if (_flipQueued)
        {
            _flipQueued = false;
            _bouncing = true;
            (State, Timer, Angle, VerticalSpeed) = (11, 180, (byte)(_bounceAngle ^ 16), -0x180);
            SetPose(flipped: true);
            return;
        }

        var at = Position;
        if (_damage.Advance(ref at, motion, collision, grounded: Z == 0))
        {
            Position = at;
            return;
        }

        if (_bouncing)
        {
            var (z, speed, settled) = ObjectElevation.Bounce(Z, VerticalSpeed, 0x18);
            (Z, VerticalSpeed, _bouncing) = (z, speed, !settled);
            Position = motion.MoveWithSideProbes(Position, _bounceAngle, 0x23, collision, holesAreWalls: false, out _);
            return;
        }

        switch (State)
        {
            case 0:
                random.Next(); // Shared native enemy initializer.
                Wander(random);
                (State, Speed) = (8, 0x0a);
                break;
            case 8:
                if (Aligned(target, 8))
                    Charge(target);
                else if (--Timer == 0 || !Move(collision))
                    Wander(random);
                else
                    Animate();
                break;
            case 9:
                if ((--ChargeTimer & 3) == 0 && Speed < 0x3c)
                    Speed += 5;
                if (Move(collision))
                    Animate();
                else
                    (State, Timer) = (10, 30);
                break;
            case 10:
                if (Aligned(target, 8))
                    Charge(target);
                else if (--Timer == 0)
                {
                    (State, Speed) = (8, 0x0a);
                    Wander(random);
                }
                else
                    Animate();
                break;
            case 11:
                if (--Timer == 0)
                {
                    (State, Speed, VerticalSpeed) = (12, 0x1e, -0x180);
                    Position = Position with { X = unchecked((ushort)(Position.X + 0x100)) };
                    SetPose(flipped: false);
                }
                else
                {
                    if (Timer < 60)
                    {
                        var dx = (Timer & 6) is 0 or 6 ? 0x100 : -0x100;
                        Position = Position with { X = unchecked((ushort)(Position.X + dx)) };
                    }
                    Animate();
                }
                break;
            case 12:
                Move(collision);
                Animate();
                (Z, VerticalSpeed) = ObjectElevation.Advance(Z, VerticalSpeed, 0x18);
                if (Z == 0)
                {
                    State = 8;
                    if (Aligned(target, 16))
                        Charge(target);
                    else
                        Speed = 0x0a;
                }
                break;
        }
    }

    private bool Move(ReadOnlySpan<byte> collision)
    {
        Position = motion.MoveWithSideProbes(Position, Angle, Speed, collision, holesAreWalls: true, out var progressed);
        return progressed;
    }

    private bool Aligned(WalkingPosition target, int distance)
        => Math.Abs((Position.X >> 8) - (target.X >> 8)) <= distance ||
           Math.Abs((Position.Y >> 8) - (target.Y >> 8)) <= distance;

    private void Charge(WalkingPosition target)
    {
        Angle = (byte)((ContactGeometry.AngleToward(Position, target, motion.ContactAngles) + 4) & 0x18);
        (State, Speed, ChargeTimer) = (9, 0x0a, 150);
    }

    private void Wander(OracleRandom random)
    {
        var (_, high, low) = random.Next();
        (Angle, Timer) = ((byte)(high & 0x18), (byte)((low & 0x30) + 0x30));
    }

    private void SetPose(bool flipped) => (Pose, AnimationTimer) = (0, (byte)(flipped ? 8 : 16));

    private void Animate()
    {
        if (--AnimationTimer == 0)
            (Pose, AnimationTimer) = (Pose ^ 1, (byte)(Flipped ? 8 : 16));
    }
}
