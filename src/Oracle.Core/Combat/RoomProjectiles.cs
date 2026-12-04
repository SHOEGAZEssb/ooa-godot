namespace Oracle.Core;

internal interface IEnemyRoomProjectile
{
    bool Active { get; }
    void Tick(ActorMotion motion, ReadOnlySpan<byte> collision);
    void CheckContact(SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion, ShieldGuard? shield = null);
}

/// <summary>Room-local projectile slots, allocated and updated in native order.</summary>
internal sealed class RoomProjectiles
{
    private readonly IEnemyRoomProjectile?[] _parts = new IEnemyRoomProjectile?[RoomPartSlots.Capacity];
    private RoomPartSlots _slots = new();
    public IEnumerable<EnemyArrow> Arrows => _parts.OfType<EnemyArrow>();
    public IEnumerable<OctorokStone> Stones => _parts.OfType<OctorokStone>();

    internal void BindSlots(RoomPartSlots slots)
    {
        if (_parts.Any(part => part is not null))
            throw new InvalidOperationException("Bind the projectile pool before admitting any projectiles.");
        _slots = slots;
    }

    public void SpawnArrow(WalkingPosition origin, byte angle)
    {
        var slot = _slots.Reserve();
        if (slot >= 0)
            _parts[slot] = new EnemyArrow(origin, angle, (byte)slot);
    }

    public void SpawnStone(WalkingPosition origin, byte angle)
    {
        var slot = _slots.Reserve();
        if (slot >= 0)
            _parts[slot] = new OctorokStone(origin, angle, (byte)slot);
    }

    public void Tick(ActorMotion motion, ReadOnlySpan<byte> collision)
    {
        for (var index = 0; index < _parts.Length; index++)
        {
            if (_parts[index] is not { } part)
                continue;
            part.Tick(motion, collision);
            if (!part.Active)
                Release(index);
        }
    }

    public void CheckContacts(SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion, ShieldGuard? shield = null)
    {
        foreach (var part in _parts)
            part?.CheckContact(blade, target, link, motion, shield);
    }

    internal void CheckContactAt(int slot, SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion, ShieldGuard? shield = null)
        => _parts[slot]?.CheckContact(blade, target, link, motion, shield);

    public void Clear()
    {
        for (var index = 0; index < _parts.Length; index++)
            if (_parts[index] is not null)
                Release(index);
    }

    private void Release(int index)
    {
        _parts[index] = null;
        _slots.Release(index);
    }
}
