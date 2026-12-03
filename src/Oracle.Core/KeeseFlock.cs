namespace Oracle.Core;

/// <summary>Admit and advance a flock in native slot order using the shared room stream.</summary>
public sealed class KeeseFlock
{
    private readonly RoomCollision _room;
    private readonly OracleRandom _random;
    private readonly FlyingMotion _motion;
    private int _frame;

    public KeeseFlock(FlyingMotion motion, RoomCollision room, OracleRandom random,
        ScreenEdge direction, RandomEnemyRule rule)
    {
        if (rule.Enemy != 0x32 || rule.Subtype != 0 || !rule.CanSpawnOnSolids)
            throw new NotSupportedException("This flying actor profile requires ordinary Keese with unrestricted tiles.");
        (_room, _random, _motion) = (room, random, motion);
        var placement = new RandomEnemyPlacement(random);
        var actors = new List<Keese>(rule.Count);
        for (var index = 0; index < rule.Count; index++)
            if (placement.PlaceOnScroll(direction, large: true) is { } position)
                actors.Add(new Keese(position, motion));
        Actors = actors;
    }

    public IReadOnlyList<Keese> Actors { get; }
    public int EnemyCount => Actors.Count(enemy => enemy.Defeat.Age < EnemyDefeatPuff.Duration);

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

    public void Tick()
    {
        foreach (var actor in Actors)
            actor.Tick(_random, _frame, _room.Tiles);
        _frame++;
    }
}
