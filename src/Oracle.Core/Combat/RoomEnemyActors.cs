namespace Oracle.Core;

/// <summary>Room-local actor admission from resolved object records, without a room-specific factory.</summary>
public sealed class RoomEnemyActors
{
    private RoomEnemyActors(KeeseFlock? keese = null, StalfosGroup? stalfos = null, GelGroup? gels = null,
        ulong? gelDropProbability = null, bool hasUnsupportedEnemies = false,
        FixedEnemyVisit? fixedVisit = null)
        => (Keese, Stalfos, Gels, _gelDropProbability, HasUnsupportedEnemies, _fixedVisit) =
            (keese, stalfos, gels, gelDropProbability, hasUnsupportedEnemies, fixedVisit);

    private readonly ulong? _gelDropProbability;
    private readonly FixedEnemyVisit? _fixedVisit;

    public KeeseFlock? Keese { get; }
    public StalfosGroup? Stalfos { get; }
    public GelGroup? Gels { get; }
    public IReadOnlyList<DarknutPatrol> Darknuts => _fixedVisit?.Darknuts ?? [];
    public IReadOnlyList<TileDropProducer> TileDropProducers => _fixedVisit?.Producers ?? [];
    public bool HasUnsupportedEnemies { get; }
    public LinkRestrictions Restrictions => Gels?.Restrictions ?? LinkRestrictions.None;

    /// <summary>Only publish a count when every native enemy producer can be represented.</summary>
    public int? EnemyCount => HasUnsupportedEnemies ? null : Keese?.EnemyCount ?? Stalfos?.EnemyCount ?? Gels?.EnemyCount ?? _fixedVisit?.EnemyCount ?? 0;

    public static RoomEnemyActors Admit(LayoutAddress room, IEnumerable<RoomObjectRecord> objects, ActorMotion motion,
        RoomCollision collision, OracleRandom random, ScreenEdge? incomingDirection = null, byte defeated = 0,
        Func<byte, bool>? tileAllowed = null, BodyContact? stalfosBody = null, ulong? gelDropProbability = null,
        ulong? stalfosDropProbability = null, DarknutCapture? darknut = null, bool hasRedDarknut = false,
        Func<int, byte>? metatileAt = null)
    {
        var records = objects.ToArray();
        if (FixedEnemyVisit.Admit(records, motion.Game == Game.Seasons ? darknut?.Motion : null,
                collision, random, defeated, hasRedDarknut, metatileAt) is { } fixedVisit)
            return new(fixedVisit: fixedVisit);

        var fixedKeese = new List<PositionedEnemyPlacement>();
        var fixedStalfos = new List<PositionedEnemyPlacement>();
        RandomEnemyRule? randomGroup = null;
        var unknown = false;
        foreach (var actor in records)
        {
            if (actor is { Kind: RoomObjectKind.FixedEnemy, Id: 0x32, Subtype: 0, Flags: 0 })
                fixedKeese.Add(actor.FixedEnemyIn(room.Index));
            else if (actor is { Kind: RoomObjectKind.FixedEnemy, Id: 0x31, Subtype: 0, Flags: 0 } &&
                room.Group is 4 or 5 && stalfosBody is not null)
                fixedStalfos.Add(actor.FixedEnemyIn(room.Index));
            else if (actor is { Kind: RoomObjectKind.RandomEnemy, Subtype: 0 } &&
                randomGroup is null && room.Group >= 4 && incomingDirection is not null &&
                (actor.Id == 0x32 && (actor.Flags & 4) != 0 ||
                    (actor.Flags & 7) == 0 && tileAllowed is not null &&
                    (actor.Id == 0x43 && motion.Game == Game.Ages || actor.Id == 0x31 && stalfosBody is not null)))
                randomGroup = new(room.Index, actor.Flags, actor.Id, actor.Subtype);
            else if (actor.Kind is RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop)
                unknown = true;
        }

        // Mixed encounters need the native slot and RNG ordering for all
        // producers. Don't start a partial flock or misreport a cleared room.
        var fixedCount = fixedKeese.Count + fixedStalfos.Count;
        if (unknown || fixedCount > 8 || fixedCount != 0 && randomGroup is not null ||
            fixedKeese.Count != 0 && fixedStalfos.Count != 0)
            return new(hasUnsupportedEnemies: true);
        if (randomGroup is { } rule && incomingDirection is { } edge)
            return rule.Enemy switch
            {
                0x32 => new(keese: new KeeseFlock(motion, collision, random, edge, rule, defeated)),
                0x31 => new(stalfos: new StalfosGroup(motion, collision, random, edge, rule, tileAllowed!, defeated,
                    stalfosBody!.Value)),
                0x43 => new(gels: new GelGroup(motion, random, edge, rule, tileAllowed!, defeated), gelDropProbability: gelDropProbability),
                _ => throw new InvalidOperationException("Unsupported random enemy admitted."),
            };
        if (fixedStalfos.Count != 0)
            return new(stalfos: StalfosGroup.AdmitFixed(motion, collision, random, fixedStalfos, defeated, stalfosBody,
                stalfosDropProbability));
        return new(keese: fixedKeese.Count == 0 ? null : new KeeseFlock(motion, collision, random, fixedKeese, defeated));
    }

    public bool TrySword(SwordBlade blade, WalkingPosition position, BodyContact body)
        => Keese?.TrySword(blade, position, body) ?? Stalfos?.TrySword(blade, position) ?? Gels?.TrySword(blade) ?? false;

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition position)
        => Keese?.TryContact(profile, link, position) ?? Stalfos?.TryContact(link, position) ?? Gels?.TryAttach(position) ?? false;

    internal IEnumerable<EnemyLootSource> LootSources()
    {
        if (Keese is { } keese)
            foreach (var actor in keese.Actors)
                if (actor.Defeat.Age == 0)
                    yield return new(0x32, actor.Position, actor.Defeat);
        if (Stalfos is { } stalfos)
            foreach (var actor in stalfos.Actors)
                if (actor.Defeat.Age == 0)
                    yield return new(0x31, actor.Position, actor.Defeat);
        if (Gels is { } gels)
            foreach (var actor in gels.Actors)
                if (actor.Defeat.Age == 0)
                    yield return new(0x43, actor.Position, actor.Defeat);
        foreach (var actor in Darknuts)
            if (actor.Defeat.Age == 0)
                yield return new(0x48, actor.Position, actor.Defeat);
    }

    internal void RememberDefeats(RoomEnemyMemory memory, byte room, ulong? keeseDropProbability = null)
    {
        Keese?.RememberDefeats(memory, room, keeseDropProbability);
        Stalfos?.RememberDefeats(memory, room);
        Gels?.RememberDefeats(memory, room, _gelDropProbability);
        _fixedVisit?.RememberDefeats(memory, room);
    }

    internal void OnSwordStarted()
    {
        Gels?.StartSwordSound();
        Stalfos?.OnSwordStarted();
    }

    /// <summary>Advance admitted actors once in native producer order.</summary>
    public void Tick(int frame, WalkingPosition target = default, ReadOnlySpan<byte> collision = default,
        bool pressed = false, byte angle = 0xff, bool visitKeeseClock = false,
        Func<byte, bool>? dropAvailable = null, Func<TileProducedDrop, bool>? allocateDrop = null)
    {
        if (visitKeeseClock)
            Keese?.Tick();
        else
            Keese?.Tick(frame);
        _fixedVisit?.Tick(target, collision, dropAvailable, allocateDrop);
        Stalfos?.Tick(target, collision);
        if (!collision.IsEmpty)
            Gels?.Tick(target, collision, frame + 1, pressed, angle);
    }
}
