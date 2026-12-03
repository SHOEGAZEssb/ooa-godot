namespace Oracle.Core;

/// <summary>Admit and advance a flock in native slot order using the shared room stream.</summary>
public sealed class KeeseFlock
{
    private readonly RoomCollision _room;
    private readonly OracleRandom _random;
    private readonly ActorMotion _motion;
    private int _frame;

    public KeeseFlock(ActorMotion motion, RoomCollision room, OracleRandom random,
        ScreenEdge direction, RandomEnemyRule rule, byte defeated = 0)
    {
        if (rule.Enemy != 0x32 || rule.Subtype != 0 || !rule.CanSpawnOnSolids)
            throw new NotSupportedException("This flying actor profile requires ordinary Keese with unrestricted tiles.");
        (_room, _random, _motion) = (room, random, motion);
        Actors = new RandomEnemyPlacement(random).PlaceGroupWithSlots(rule, direction, large: true, defeated: defeated)
            .Select(spawn => new Keese(spawn.Position, motion, spawn.Slot)).ToArray();
    }

    public KeeseFlock(ActorMotion motion, RoomCollision room, OracleRandom random,
        IEnumerable<PositionedEnemyPlacement> placements, byte defeated = 0)
    {
        (_room, _random, _motion) = (room, random, motion);
        var actors = new List<Keese>();
        byte slot = 0;
        foreach (var placement in placements)
        {
            if (placement is not { Flags: 0, Enemy: 0x32, Subtype: 0 } || slot >= 8)
                throw new NotSupportedException("This flying actor profile requires ordinary positioned Keese.");
            if ((defeated & (1 << slot)) == 0)
                actors.Add(new Keese(placement.Position, motion, slot));
            slot++;
        }
        Actors = actors;
    }

    public IReadOnlyList<Keese> Actors { get; }
    public int EnemyCount => Actors.Count(enemy => enemy.Defeat.CountsAsEnemy);

    public bool TrySword(SwordBlade blade, WalkingPosition link, BodyContact body)
    {
        var hit = false;
        foreach (var actor in Actors)
            hit |= actor.TrySword(blade, link, body);
        return hit;
    }

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition target)
    {
        if (!link.CanBeHit)
            return false;
        foreach (var actor in Actors)
            if (actor.CanContact && profile.Hit(actor.Position, target, _motion.ContactAngles) is { } hit)
                return link.QueueHit(hit);
        return false;
    }

    public void Tick() => Tick(_frame++);

    /// <summary>Advance using the current game frame, which can continue while actors are paused.</summary>
    public void Tick(int frame)
    {
        foreach (var actor in Actors)
            actor.Tick(_random, frame, _room.Tiles);
    }
}
