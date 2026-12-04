namespace Oracle.Core;

/// <summary>Weapon clash recoil is recorded during contact and applied at the next weapon update.</summary>
internal sealed class RoomWeaponContact
{
    private byte _clashTicks, _clashAngle;

    internal SwordImpact Strike(DarknutPatrol darknut, SwordBlade blade, WalkingPosition position)
    {
        if (blade.Damage == 0)
            return SwordImpact.None;
        var impact = darknut.ReceiveSword(blade, position, out var ticks, out var angle);
        QueueClash(ticks, angle);
        return impact;
    }

    internal void QueueClash(byte ticks, byte angle)
    {
        if (ticks != 0)
            (_clashTicks, _clashAngle) = (ticks, angle);
    }

    internal static EnemyContact? Touch(DarknutPatrol darknut, WalkingPosition position, LinkVitality link, SwordImpact outgoing)
        => link.CanBeHit && darknut.ContactWith(position, outgoing) is { } hit && link.QueueHit(hit) ? hit.Source : null;

    internal void Update(LinkVitality link)
    {
        if (_clashTicks == 0)
            return;
        link.ApplyWeaponRecoil(_clashAngle, _clashTicks);
        Clear();
    }

    internal void Clear() => _clashTicks = 0;
}
