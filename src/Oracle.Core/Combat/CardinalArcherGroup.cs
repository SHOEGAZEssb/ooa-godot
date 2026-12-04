namespace Oracle.Core;

/// <summary>Shared actor, projectile and contact phases for ordinary and script-admitted archers.</summary>
internal sealed class CardinalArcherGroup
{
    private readonly RoomProjectiles _projectiles = new();

    internal IReadOnlyList<CardinalArcher> Actors { get; set; } = [];
    internal IEnumerable<EnemyArrow> Arrows => _projectiles.Arrows;

    internal void Tick(ActorMotion motion, OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        foreach (var actor in Actors)
        {
            actor.Tick(random, target, collision);
            if (actor.ArrowRequested)
                _projectiles.SpawnArrow(actor.Position, actor.Angle);
        }
        _projectiles.Tick(motion, collision);
    }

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
