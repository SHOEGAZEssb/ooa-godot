namespace Oracle.Core;

/// <summary>Original side-view enemy probes, angle selection and velocity for the Darknut.</summary>
internal sealed class DarknutMotion(byte[] tables)
{
    internal const int ByteCount = RecoilVelocity + 128;
    private const int Contact = SwordPatrolKinematics.ByteCount;
    private const int Guard = Contact + 26;
    private const int KnockbackCollision = Guard + 16;
    private const int Response = KnockbackCollision + 16;
    private const int RecoilVelocity = Response + 6;

    internal int HurtProtection => tables[Response];
    internal int HurtKnockback => tables[Response + 1];
    internal int ClashProtection => tables[Response + 2];
    internal int ClashKnockback => tables[Response + 3];
    internal byte LinkClashKnockback => tables[Response + 4];
    internal int InitialHealth => tables[Response + 5];

    internal bool Guards(int facing, int incoming) =>
        (tables[Guard + facing * 4 + (incoming >> 3)] & (1 << (incoming & 7))) != 0;

    internal byte DamageFromSword(SwordBlade blade, WalkingPosition position) =>
        ContactGeometry.Overlaps(position, blade.Center, tables[Contact + 20] + blade.RadiusY, tables[Contact + 21] + blade.RadiusX)
            ? blade.Damage : (byte)0;


    internal SwordPatrolKinematics Kinematics { get; } = new(tables, KnockbackCollision, RecoilVelocity);

    internal int AngleToward(WalkingPosition position, WalkingPosition target) => Kinematics.AngleToward(position, target);

    internal (WalkingPosition Position, bool Moved) Move(WalkingPosition position, int angle, bool chasing,
        ReadOnlySpan<byte> collision, bool recoiling = false) => Kinematics.Move(position, angle, chasing, collision, recoiling);

    internal LinkHit? ContactHit(WalkingPosition body, int angle, int frame, WalkingPosition link, SwordImpact outgoing)
    {
        const int linkRadius = 6;
        if ((outgoing & SwordImpact.Hit) == 0 && ContactGeometry.Overlaps(body, link, tables[Contact + 20] + linkRadius, tables[Contact + 21] + linkRadius))
            return CreateHit(body, link, tables[Contact + 22], EnemyContact.Body);

        var sword = SwordAt(body, angle, frame);
        if ((outgoing & SwordImpact.Clash) == 0 && ContactGeometry.Overlaps(sword.Center, link, sword.Y + linkRadius, sword.X + linkRadius))
            return CreateHit(sword.Center, link, tables[Contact + 23], EnemyContact.Sword);

        return null;
    }

    private SwordEnemyWeaponShape SwordAt(WalkingPosition body, int angle, int frame)
        => SwordEnemyWeaponShape.At(tables.AsSpan(Contact, SwordEnemyWeaponShape.TableBytes), body, angle, frame);

    internal int? ClashAngle(WalkingPosition position, int angle, int frame, WalkingPosition link, SwordBlade blade)
    {
        var sword = SwordAt(position, angle, frame);
        return ContactGeometry.Overlaps(sword.Center, blade.Center, sword.Y + blade.RadiusY, sword.X + blade.RadiusX)
            ? AngleToward(sword.Center, link) : null;
    }

    private LinkHit CreateHit(WalkingPosition attacker, WalkingPosition link, byte damage, EnemyContact contact)
        => new(damage, (byte)AngleToward(attacker, link), tables[Contact + 24], tables[Contact + 25], contact);

}
