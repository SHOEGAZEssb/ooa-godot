namespace Oracle.Core;

/// <summary>Room-local actor admission from resolved object records, without a room-specific factory.</summary>
public sealed class RoomEnemyActors
{
    private RoomEnemyActors(KeeseFlock? keese, bool hasUnsupportedEnemies)
        => (Keese, HasUnsupportedEnemies) = (keese, hasUnsupportedEnemies);

    public KeeseFlock? Keese { get; }
    public bool HasUnsupportedEnemies { get; }

    /// <summary>Only publish a count when every native enemy producer can be represented.</summary>
    public int? EnemyCount => HasUnsupportedEnemies ? null : Keese?.EnemyCount ?? 0;

    public static RoomEnemyActors Admit(LayoutAddress room, IEnumerable<RoomObjectRecord> objects, ActorMotion motion,
        RoomCollision collision, OracleRandom random, ScreenEdge? incomingDirection = null, byte defeated = 0)
    {
        var fixedKeese = new List<PositionedEnemyPlacement>();
        RandomEnemyRule? randomKeese = null;
        var unknown = false;
        foreach (var actor in objects)
        {
            if (actor is { Kind: RoomObjectKind.FixedEnemy, Id: 0x32, Subtype: 0, Flags: 0 })
                fixedKeese.Add(actor.FixedEnemyIn(room.Index));
            else if (actor is { Kind: RoomObjectKind.RandomEnemy, Id: 0x32, Subtype: 0 } &&
                randomKeese is null && room.Group >= 4 && incomingDirection is not null && (actor.Flags & 4) != 0)
                randomKeese = new(room.Index, actor.Flags, actor.Id, actor.Subtype);
            else if (actor.Kind is RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop)
                unknown = true;
        }

        // Mixed encounters need the native slot and RNG ordering for all
        // producers. Don't start a partial flock or misreport a cleared room.
        if (unknown || fixedKeese.Count > 8 || fixedKeese.Count != 0 && randomKeese is not null)
            return new(null, hasUnsupportedEnemies: true);
        if (randomKeese is { } rule && incomingDirection is { } edge)
            return new(new KeeseFlock(motion, collision, random, edge, rule, defeated), hasUnsupportedEnemies: false);
        return new(fixedKeese.Count == 0 ? null : new KeeseFlock(motion, collision, random, fixedKeese, defeated),
            hasUnsupportedEnemies: false);
    }

    public bool TrySword(SwordBlade blade, WalkingPosition position, BodyContact body)
        => Keese?.TrySword(blade, position, body) ?? false;

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition position)
        => Keese?.TryContact(profile, link, position) ?? false;

    internal void RememberDefeats(RoomEnemyMemory memory, byte room) => Keese?.RememberDefeats(memory, room);

    /// <summary>Advance admitted actors once in native producer order.</summary>
    public void Tick(int frame) => Keese?.Tick(frame);
}
