namespace Oracle.Core;

/// <summary>Ordinary room Gels, admitted and advanced in native enemy slot order.</summary>
public sealed class GelGroup
{
    private readonly OracleRandom _random;
    private readonly Gel[] _actors;

    public GelGroup(ActorMotion motion, OracleRandom random, ScreenEdge incoming, RandomEnemyRule rule,
        Func<byte, bool> tileAllowed, byte defeated = 0)
        : this(motion, random, EnemyRoomArrival.FromScroll(incoming), rule, tileAllowed, defeated)
    {
    }

    internal GelGroup(ActorMotion motion, OracleRandom random, EnemyRoomArrival arrival, RandomEnemyRule rule,
        Func<byte, bool> tileAllowed, byte defeated)
    {
        _random = random;
        _actors = new RandomEnemyPlacement(random).PlaceGroupWithSlots(rule, arrival, large: true, tileAllowed, defeated)
            .Select(spawn => new Gel(spawn.Position, motion, spawn.Slot)).ToArray();
    }

    public IReadOnlyList<Gel> Actors => _actors;
    public int EnemyCount => _actors.Count(actor => actor.Defeat.CountsAsEnemy);
    public LinkRestrictions Restrictions { get; private set; }

    /// <summary>Advance AI before checking weapon or attachment contact. Use the resulting restrictions next frame.</summary>
    public void Tick(WalkingPosition target, ReadOnlySpan<byte> collision, int frame, bool pressed, byte angle)
    {
        Restrictions = LinkRestrictions.None;
        foreach (var actor in _actors)
            Restrictions |= actor.Tick(_random, target, collision, frame, pressed, angle);
    }

    internal void InitializeForScroll(WalkingPosition target, ReadOnlySpan<byte> collision, int frame)
    {
        foreach (var actor in Actors.Where(actor => actor.Phase == GelPhase.Entering))
            actor.Tick(_random, target, collision, frame);
    }

    internal void StartSwordSound() => _random.Next();

    public bool TrySword(SwordBlade blade)
    {
        var hit = false;
        foreach (var actor in _actors)
            hit |= actor.TrySword(blade);
        return hit;
    }

    public bool TryAttach(WalkingPosition link)
    {
        var attached = false;
        foreach (var actor in _actors)
            attached |= actor.TryAttach(link);
        return attached;
    }

    internal void RememberDefeats(RoomEnemyMemory memory, byte room, ItemDropRules? loot)
    {
        foreach (var actor in _actors)
        {
            actor.Defeat.Remember(memory, room);
            actor.Defeat.ConsumeDropRoll(_random, loot, 0x43);
        }
    }
}
