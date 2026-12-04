namespace Oracle.Core;

/// <summary>Ordinary Stalfos admitted in native slot order using the shared room stream.</summary>
public sealed class StalfosGroup
{
    private readonly OracleRandom _random;
    private readonly RoomCollision _collision;
    private readonly BodyContact? _body;
    private readonly bool _fixedSlots;

    internal StalfosGroup(ActorMotion motion, RoomCollision collision, OracleRandom random, EnemyRoomArrival arrival,
        RandomEnemyRule rule, Func<byte, bool> tileAllowed, byte defeated, BodyContact body)
    {
        (_collision, _random, _body) = (collision, random, body);
        Actors = new RandomEnemyPlacement(random).PlaceGroupWithSlots(rule, arrival, large: true, tileAllowed, defeated)
            .Select(spawn => new Stalfos(new(rule.Room, 0, rule.Enemy, rule.Subtype,
                (byte)(spawn.Position.Y >> 8), (byte)(spawn.Position.X >> 8)), motion, spawn.Slot)).ToArray();
    }

    private StalfosGroup(ActorMotion motion, RoomCollision collision, OracleRandom random,
        IReadOnlyList<PositionedEnemyPlacement> placements, byte defeated, BodyContact? body)
    {
        (_collision, _random, _body, _fixedSlots) = (collision, random, body, true);
        // Keep native slot numbers even when a prior actor is defeated or handled elsewhere.
        Actors = placements.Select((placement, index) => (Placement: placement, Slot: index + 1))
            .Where(actor => actor.Placement is { Enemy: 0x31, Subtype: 0, Flags: 0 } &&
                (actor.Slot > 7 || (defeated & (1 << actor.Slot)) == 0))
            .Select(actor => new Stalfos(actor.Placement, motion, (byte)actor.Slot)).ToArray();
    }

    internal static StalfosGroup AdmitFixed(ActorMotion motion, RoomCollision collision, OracleRandom random,
        IReadOnlyList<PositionedEnemyPlacement> placements, byte defeated, BodyContact? body)
        => new(motion, collision, random, placements, defeated, body);

    public IReadOnlyList<Stalfos> Actors { get; }
    public int EnemyCount => Actors.Count(enemy => enemy.Defeat.CountsAsEnemy);

    internal bool TrySword(SwordBlade blade, WalkingPosition position)
    {
        if (_body is not { } body)
            return false;
        var hit = false;
        foreach (var actor in Actors)
            hit |= actor.TrySword(blade, position, body);
        return hit;
    }

    internal bool TryContact(LinkVitality link, WalkingPosition position)
        => _body is { } body && Actors.Any(actor => actor.TryContact(body, link, position));

    internal void RememberDefeats(RoomEnemyMemory memory, byte room, ItemDropRules? loot)
    {
        foreach (var actor in Actors)
        {
            actor.Defeat.Remember(memory, room);
            actor.Defeat.ConsumeDropRoll(_random, loot, 0x31);
        }
    }

    internal void OnSwordStarted()
    {
        if (_fixedSlots)
            _random.Next();
    }

    internal void InitializeForScroll(WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        foreach (var actor in Actors.Where(actor => actor.State == 0))
            actor.Tick(_random, target, collision);
    }

    internal void Tick(WalkingPosition target, ReadOnlySpan<byte> collision = default)
    {
        var current = collision.IsEmpty ? _collision.Tiles : collision;
        foreach (var actor in Actors)
            actor.Tick(_random, target, current);
    }
}
