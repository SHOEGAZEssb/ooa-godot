namespace Oracle.Core;

/// <summary>Native enemy arrow part ($1a, subtype 0), independent of the actor that fires it.</summary>
public sealed class EnemyArrow
{
    private enum Impact : byte { None = 0, Link = 0x80, Weapon = 0x84 }

    private static readonly (int Y, int X, int RadiusY, int RadiusX)[] Profiles =
        [(-8, -5, 6, 3), (2, 8, 3, 6), (8, 5, 6, 3), (2, -8, 3, 6)];

    private readonly int _radiusY;
    private readonly int _radiusX;
    private Impact _impact;
    private bool _new = true;
    private short _verticalSpeed;
    public WalkingPosition Position { get; private set; }
    public byte Slot { get; }
    public byte Angle { get; private set; }
    public short Z { get; private set; }
    public int BounceRemaining { get; private set; }
    public bool Active { get; private set; } = true;
    public int Pose => BounceRemaining != 0 ? 4 + ((32 - BounceRemaining) / 6 & 3) : Angle >> 3;
    public byte PendingImpact => (byte)_impact;

    public EnemyArrow(WalkingPosition origin, byte angle, byte slot = 0)
    {
        if (angle > 0x18 || (angle & 7) != 0)
            throw new ArgumentOutOfRangeException(nameof(angle));
        var (y, x, ry, rx) = Profiles[angle >> 3];
        // The native part inherits only whole-pixel coordinates.
        Position = new(unchecked((ushort)(((origin.X >> 8) + x) << 8)),
            unchecked((ushort)(((origin.Y >> 8) + y) << 8)));
        (Angle, _radiusY, _radiusX, Slot) = (angle, ry, rx, slot);
    }

    public void Tick(ActorMotion motion, ReadOnlySpan<byte> collision)
    {
        if (!Active)
            return;
        // The native part initializes on the same update it is allocated.
        if (_new)
        {
            _new = false;
            return;
        }
        var pending = _impact;
        _impact = Impact.None;
        if (pending == Impact.Link)
        {
            Active = false;
            return;
        }
        if (BounceRemaining != 0)
        {
            if (--BounceRemaining == 0)
            {
                Active = false;
                return;
            }
            Z = (short)Math.Min(0, Z + _verticalSpeed);
            if (Z < 0)
                _verticalSpeed += 0x0e;
            Position = motion.Step(Position, Angle, speed: 1); // $40
            return;
        }

        if (pending == Impact.Weapon)
        {
            Bounce();
            return;
        }
        var tile = ActorMotion.TileCollision(Position, collision);
        if (tile == 0xff)
            Active = false;
        else if (motion.BlocksProjectile(Position, tile))
            Bounce();
        else
            Position = motion.Step(Position, Angle, speed: 4); // $200
    }

    public void CheckContact(SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion)
    {
        if (!Active || BounceRemaining != 0 || _impact != Impact.None)
            return;
        if (blade.HitsActor(Position, _radiusY, _radiusX))
        {
            _impact = Impact.Weapon;
            return;
        }
        if (ContactGeometry.Overlaps(Position, target, _radiusY + 6, _radiusX + 6) &&
            link.QueueHit(new(0xfc, ContactGeometry.AngleToward(Position, target, motion.ContactAngles), 0x22, 0x0f, EnemyContact.Projectile)))
            _impact = Impact.Link;
    }

    private void Bounce()
    {
        BounceRemaining = 32;
        _verticalSpeed = -0xe0;
        Angle ^= 0x10;
    }
}
