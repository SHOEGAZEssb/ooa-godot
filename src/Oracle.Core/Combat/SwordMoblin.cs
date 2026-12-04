namespace Oracle.Core;

/// <summary>A native sword-bearing Masked Moblin with the shared sword gait and ordinary damage response.</summary>
public sealed class SwordMoblin
{
    private readonly SwordMoblinResources _resources;
    private readonly SwordEnemyGait _gait;
    private readonly ActorMotion _motion;
    private readonly EnemyDamageResponse _damage;
    private readonly BodyContact _body;
    private int _swordSlot = -1;
    private int _bladeProtection;
    private byte? _queuedClashAngle;

    internal SwordMoblin(WalkingPosition position, byte subtype, SwordMoblinResources resources, ActorMotion motion,
        OracleRandom random, byte placementBit)
    {
        _resources = resources;
        _motion = motion;
        _gait = new(resources.Kinematics, random, position, 20 - 4 * subtype, turnMask: 3);
        _damage = new(resources.Health, placementBit);
        _body = new(resources.RadiusY, resources.RadiusX, resources.BodyDamage, 0x22, 0x0f);
    }

    /// <summary>The whole and fractional native sprite position.</summary>
    public WalkingPosition Position => _gait.Position;
    /// <summary>The native patrol, notice, or chase state.</summary>
    public int State => _gait.State;
    /// <summary>The original cardinal animation direction.</summary>
    public int Direction => _gait.Direction;
    /// <summary>The current two-frame walk pose.</summary>
    public int Frame => _gait.Frame;
    /// <summary>Whether the actor has entered the room and is not yet a puff.</summary>
    public bool Visible => State != 0 && Defeat.Age < 0;
    /// <summary>Remaining native health units.</summary>
    public int Health => _damage.Health;
    /// <summary>The common defeat animation and count delay.</summary>
    public EnemyDefeatPuff Defeat => _damage.Defeat;
    internal int SwordSlot => _swordSlot;
    internal int Protection => _damage.Protection;
    internal int KnockbackAngle => _damage.KnockbackAngle;
    internal int KnockbackTicks => _damage.KnockbackTicks;

    internal void Tick(WalkingPosition target, ReadOnlySpan<byte> collision, RoomPartSlots slots)
    {
        // The native actor retries initialization without consuming RNG until its sword fits.
        if (State == 0 && (_swordSlot = slots.Reserve()) < 0)
            return;
        if (!TickRecoil(collision))
            _gait.Tick(target, collision);
    }

    internal bool TickRecoil(ReadOnlySpan<byte> collision)
    {
        if (_bladeProtection > 0)
            _bladeProtection--;
        var position = Position;
        var handled = _damage.Advance(ref position, _motion, collision, grounded: true);
        _gait.Position = position;
        if (_queuedClashAngle is { } angle)
        {
            _damage.Clash(angle, 9, 0xf6);
            _queuedClashAngle = null;
            return true;
        }
        return handled;
    }

    internal void AdvanceLinkedPart(RoomPartSlots slots)
    {
        // The smoke is allocated during the enemy phase while the sword still occupies its slot.
        if (_swordSlot < 0 || Defeat.Age < 0)
            return;
        slots.Release(_swordSlot);
        _swordSlot = -1;
    }

    private bool Guards(WalkingPosition link)
    {
        if (_damage.KnockbackTicks != 0)
            return false;
        var incoming = ContactGeometry.AngleToward(Position, link, _motion.ContactAngles);
        return (_resources.Guard[Direction * 4 + (incoming >> 3)] & (1 << (incoming & 7))) != 0;
    }

    internal LinkHit? ContactWith(WalkingPosition target, SwordImpact outgoing = SwordImpact.None)
    {
        if (!Visible || Health == 0)
            return null;
        if ((outgoing & SwordImpact.Hit) == 0 && _body.Hit(Position, target, _motion.ContactAngles) is { } body)
            return body;
        if (_swordSlot < 0 || (outgoing & SwordImpact.Clash) != 0 || !Guards(target))
            return null;
        var blade = SwordEnemyWeaponShape.At(_resources.SwordShape, Position, _gait.Angle, Frame);
        return new BodyContact(blade.Y, blade.X, _resources.SwordDamage, 0x22, 0x0f)
            .Hit(blade.Center, target, _motion.ContactAngles) is { } sword ? sword with { Source = EnemyContact.Sword } : null;
    }

    internal SwordImpact ResolveSword(SwordBlade blade, WalkingPosition target, RoomWeaponContact weapon)
    {
        if (!Visible || Health == 0 || blade.Damage == 0)
            return SwordImpact.None;
        var result = !Guards(target) && _damage.TryStrike(blade, Position, target, _body, _motion.ContactAngles)
            ? SwordImpact.Hit : SwordImpact.None;
        if (_swordSlot < 0 || _bladeProtection != 0 || Health == 0)
            return result;
        var shape = SwordEnemyWeaponShape.At(_resources.SwordShape, Position, _gait.Angle, Frame);
        if (!ContactGeometry.Overlaps(shape.Center, blade.Center, shape.Y + blade.RadiusY, shape.X + blade.RadiusX))
            return result;
        var recoilAngle = ContactGeometry.AngleToward(shape.Center, target, _motion.ContactAngles);
        // The sword part recoils even when the owner is already protected from a body hit.
        _bladeProtection = 10;
        _queuedClashAngle = (byte)(recoilAngle ^ 16);
        weapon.QueueClash(8, recoilAngle);
        return result | SwordImpact.Clash;
    }
}
