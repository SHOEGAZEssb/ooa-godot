namespace Oracle.Core;

/// <summary>Shared enemy hit pause, sword damage, recoil, and ordinary defeat.</summary>
internal sealed class EnemyDamageResponse(int health, byte roomSlot)
{
    private bool _justStruck;
    public int Health { get; private set; } = health;
    public int Protection { get; private set; }
    public int KnockbackAngle { get; private set; }
    public int KnockbackTicks { get; private set; }
    public EnemyDefeatPuff Defeat { get; } = new(roomSlot);

    public bool TryStrike(SwordBlade blade, WalkingPosition position, WalkingPosition link, BodyContact body,
        ReadOnlySpan<byte> angles, int actorHeight = 0)
    {
        if (Health == 0 || Protection != 0 || !blade.HitsActor(position, body.RadiusY, body.RadiusX, actorHeight))
            return false;
        Health = Math.Max(0, Health - blade.HealthDamage);
        Protection = 16;
        KnockbackTicks = 8;
        KnockbackAngle = ContactGeometry.AngleToward(position, link, angles) ^ 16;
        _justStruck = true;
        return true;
    }

    internal bool TryBlast(BombBlast blast, WalkingPosition position, BodyContact body, short elevation,
        ReadOnlySpan<byte> angles)
    {
        if (Health == 0 || Protection != 0 || !blast.Overlaps(position, elevation, body.RadiusY, body.RadiusX))
            return false;
        Health = Math.Max(0, Health - (256 - BombBlast.Damage));
        Protection = 26;
        KnockbackTicks = 15;
        KnockbackAngle = ContactGeometry.AngleToward(position, blast.Center, angles) ^ 16;
        _justStruck = true;
        return true;
    }

    internal void Clash(int angle, int ticks, int protection)
    {
        if (Protection == 0)
            Protection = protection;
        KnockbackAngle = angle;
        KnockbackTicks = ticks;
    }

    /// <summary>The native body collision notifies both Link and the enemy.</summary>
    public void ContactLanded() => _justStruck = true;

    /// <summary>Advance damage handling. Returns true when it replaces the ordinary actor update.</summary>
    public bool Advance(ref WalkingPosition position, ActorMotion motion, ReadOnlySpan<byte> collision,
        bool grounded)
    {
        if (Protection != 0)
            Protection = Protection >= 128 ? (Protection + 1) & 255 : Protection - 1;
        if (_justStruck)
        {
            _justStruck = false;
            return true;
        }
        if (KnockbackTicks > 0)
        {
            if (grounded)
            {
                position = motion.RecoilOnGround(position, KnockbackAngle, collision, out var progressed);
                KnockbackTicks = progressed ? KnockbackTicks - 1 : 0;
            }
            else
            {
                position = motion.Recoil(position, KnockbackAngle);
                KnockbackTicks--;
            }
            return true;
        }
        if (Health > 0)
            return false;
        Defeat.Advance();
        return true;
    }
}
