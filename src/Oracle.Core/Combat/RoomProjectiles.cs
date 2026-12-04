namespace Oracle.Core;

/// <summary>Room-local projectile slots, allocated and updated in native order.</summary>
internal sealed class RoomProjectiles
{
    private readonly EnemyArrow?[] _arrows = new EnemyArrow?[RoomPartSlots.Capacity];
    private RoomPartSlots _slots = new();
    public IEnumerable<EnemyArrow> Arrows => _arrows.OfType<EnemyArrow>();

    internal void BindSlots(RoomPartSlots slots)
    {
        if (Arrows.Any())
            throw new InvalidOperationException("Bind the projectile pool before admitting any arrows.");
        _slots = slots;
    }

    public void SpawnArrow(WalkingPosition origin, byte angle)
    {
        var slot = _slots.Reserve();
        if (slot >= 0)
            _arrows[slot] = new EnemyArrow(origin, angle, (byte)slot);
    }

    public void Tick(ActorMotion motion, ReadOnlySpan<byte> collision)
    {
        for (var index = 0; index < _arrows.Length; index++)
        {
            if (_arrows[index] is not { } arrow)
                continue;
            arrow.Tick(motion, collision);
            if (!arrow.Active)
                Release(index);
        }
    }

    public void CheckContacts(SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion)
    {
        foreach (var arrow in Arrows)
            arrow.CheckContact(blade, target, link, motion);
    }

    internal void CheckContactAt(int slot, SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion)
        => _arrows[slot]?.CheckContact(blade, target, link, motion);

    public void Clear()
    {
        for (var index = 0; index < _arrows.Length; index++)
            if (_arrows[index] is not null)
                Release(index);
    }

    private void Release(int index)
    {
        _arrows[index] = null;
        _slots.Release(index);
    }
}
