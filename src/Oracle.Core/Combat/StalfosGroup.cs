namespace Oracle.Core;

/// <summary>Ordinary Stalfos admitted in native slot order using the shared room stream.</summary>
public sealed class StalfosGroup
{
    private readonly OracleRandom _random;
    private readonly RoomCollision _collision;
    private readonly BodyContact _body;

    internal StalfosGroup(ActorMotion motion, RoomCollision collision, OracleRandom random, ScreenEdge direction,
        RandomEnemyRule rule, Func<byte, bool> tileAllowed, byte defeated, BodyContact body)
    {
        (_collision, _random, _body) = (collision, random, body);
        Actors = new RandomEnemyPlacement(random).PlaceGroupWithSlots(rule, direction, large: true, tileAllowed, defeated)
            .Select(spawn => new Stalfos(new(rule.Room, 0, rule.Enemy, rule.Subtype,
                (byte)(spawn.Position.Y >> 8), (byte)(spawn.Position.X >> 8)), motion, spawn.Slot)).ToArray();
    }

    public IReadOnlyList<Stalfos> Actors { get; }
    public int EnemyCount => Actors.Count(enemy => enemy.Defeat.CountsAsEnemy);

    internal bool TrySword(SwordBlade blade, WalkingPosition position)
    {
        var hit = false;
        foreach (var actor in Actors)
            hit |= actor.TrySword(blade, position, _body);
        return hit;
    }

    internal bool TryContact(LinkVitality link, WalkingPosition position)
        => Actors.Any(actor => actor.TryContact(_body, link, position));

    internal void RememberDefeats(RoomEnemyMemory memory, byte room)
    {
        foreach (var actor in Actors)
            actor.Defeat.Remember(memory, room);
    }

    internal void Tick(WalkingPosition target)
    {
        foreach (var actor in Actors)
            actor.Tick(_random, target, _collision.Tiles);
    }
}
