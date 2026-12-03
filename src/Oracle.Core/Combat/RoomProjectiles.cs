namespace Oracle.Core;

/// <summary>Room-local projectile slots, allocated and updated in native order.</summary>
internal sealed class RoomProjectiles
{
    private readonly EnemyArrow?[] _arrows = new EnemyArrow?[16];
    public IEnumerable<EnemyArrow> Arrows => _arrows.OfType<EnemyArrow>();

    public void SpawnArrow(WalkingPosition origin, byte angle)
    {
        var slot = Array.IndexOf(_arrows, null);
        if (slot >= 0)
            _arrows[slot] = new EnemyArrow(origin, angle);
    }

    public void Tick(ActorMotion motion, ReadOnlySpan<byte> collision)
    {
        for (var index = 0; index < _arrows.Length; index++)
        {
            if (_arrows[index] is not { } arrow)
                continue;
            arrow.Tick(motion, collision);
            if (!arrow.Active)
                _arrows[index] = null;
        }
    }

    public void CheckContacts(SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion)
    {
        foreach (var arrow in Arrows)
            arrow.CheckContact(blade, target, link, motion);
    }

    public void Clear() => Array.Clear(_arrows);
}
