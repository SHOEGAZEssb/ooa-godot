namespace Oracle.Core;

/// <summary>Shared actor, projectile and contact phases for ordinary and script-admitted archers.</summary>
internal sealed class CardinalArcherGroup
{
    private readonly RoomProjectiles _projectiles = new();

    internal IReadOnlyList<CardinalArcher> Actors { get; set; } = [];
    internal IEnumerable<EnemyArrow> Arrows => _projectiles.Arrows;
    internal void BindSlots(RoomPartSlots slots) => _projectiles.BindSlots(slots);

    internal void Tick(ActorMotion motion, OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision, bool tickProjectiles = true)
    {
        foreach (var actor in Actors)
            TickActor(actor, random, target, collision);
        if (tickProjectiles)
            TickArrows(motion, collision);
    }

    internal void TickActor(CardinalArcher actor, OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        actor.Tick(random, target, collision);
        if (actor.ArrowRequested)
            _projectiles.SpawnArrow(actor.Position, actor.Angle);
    }

    internal void ResolveArrowContact(int slot, ActorMotion motion, SwordBlade blade, WalkingPosition target, LinkVitality vitality)
        => _projectiles.CheckContactAt(slot, blade, target, vitality, motion);

    internal void TickArrows(ActorMotion motion, ReadOnlySpan<byte> collision) => _projectiles.Tick(motion, collision);

    internal void ResolveContacts(ActorMotion motion, BodyContact? body, SwordBlade blade, WalkingPosition target,
        LinkVitality vitality)
    {
        if (body is { } profile)
        {
            if (blade.Damage != 0)
                foreach (var actor in Actors)
                    actor.TrySword(blade, target, profile);
            foreach (var actor in Actors)
                if (actor.TryContact(profile, vitality, target))
                    break;
        }
        _projectiles.CheckContacts(blade, target, vitality, motion);
    }

    internal void Clear()
    {
        Actors = [];
        _projectiles.Clear();
    }
}
