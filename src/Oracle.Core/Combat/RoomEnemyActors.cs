namespace Oracle.Core;

/// <summary>Room-local actor admission from resolved object records, without a room-specific factory.</summary>
public sealed class RoomEnemyActors
{
    private RoomEnemyActors(KeeseFlock? keese = null, StalfosGroup? stalfos = null, GelGroup? gels = null,
        ItemDropRules? itemDrops = null, bool hasUnsupportedEnemies = false,
        FixedEnemyVisit? fixedVisit = null, ArcherVisit? archery = null)
        => (Keese, Stalfos, Gels, _itemDrops, HasUnsupportedEnemies, _fixedVisit, _archery) =
            (keese, stalfos, gels, itemDrops, hasUnsupportedEnemies, fixedVisit, archery);

    private readonly ItemDropRules? _itemDrops;
    private readonly FixedEnemyVisit? _fixedVisit;
    private readonly ArcherVisit? _archery;
    private sealed record ArcherVisit(CardinalArcherGroup Group, ActorMotion Motion, OracleRandom Random,
        RoomCollision Collision, BodyContact Body);

    public KeeseFlock? Keese { get; }
    public StalfosGroup? Stalfos { get; }
    public GelGroup? Gels { get; }
    public IReadOnlyList<DarknutPatrol> Darknuts => _fixedVisit?.Darknuts ?? [];
    public IReadOnlyList<SwordMoblin> SwordMoblins => _fixedVisit?.SwordMoblins ?? [];
    public IReadOnlyList<CardinalArcher> Archers => _archery?.Group.Actors ?? [];
    public IEnumerable<EnemyArrow> Arrows => _archery?.Group.Arrows ?? [];
    internal void BindPartSlots(RoomPartSlots slots)
    {
        _archery?.Group.BindSlots(slots);
        _fixedVisit?.BindPartSlots(slots);
    }

    internal void TickProjectiles(ReadOnlySpan<byte> collision)
    {
        _fixedVisit?.AdvanceLinkedParts();
        if (_archery is { } archery)
            archery.Group.TickArrows(archery.Motion, collision);
    }

    public IReadOnlyList<TileDropProducer> TileDropProducers => _fixedVisit?.Producers ?? [];
    public bool HasUnsupportedEnemies { get; }
    public LinkRestrictions Restrictions => Gels?.Restrictions ?? LinkRestrictions.None;

    /// <summary>Only publish a count when every native enemy producer can be represented.</summary>
    public int? EnemyCount => HasUnsupportedEnemies ? null : Keese?.EnemyCount ?? Stalfos?.EnemyCount ?? Gels?.EnemyCount ?? _fixedVisit?.EnemyCount ?? _archery?.Group.Actors.Count(actor => actor.Defeat.CountsAsEnemy) ?? 0;

    public static RoomEnemyActors Admit(LayoutAddress room, IEnumerable<RoomObjectRecord> objects, ActorMotion motion,
        RoomCollision collision, OracleRandom random, ScreenEdge? incomingDirection = null, byte defeated = 0,
        Func<byte, bool>? tileAllowed = null, BodyContact? stalfosBody = null, ItemDropRules? itemDrops = null, DarknutCapture? darknut = null, bool hasRedDarknut = false,
        Func<int, byte>? metatileAt = null, BodyContact? archerBody = null, SwordMoblinResources? swordMoblin = null)
    {
        var records = objects.ToArray();
        if (FixedEnemyVisit.Admit(records, motion.Game == Game.Seasons ? darknut?.Motion : null,
                collision, random, defeated, hasRedDarknut, metatileAt, motion, swordMoblin) is { } fixedVisit)
            return new(itemDrops: itemDrops, fixedVisit: fixedVisit);

        if (motion.Game == Game.Ages && archerBody is { } archerContact)
        {
            var sources = records.Where(actor => actor.Kind is RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or
                RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop).ToArray();
            if (sources.Length is > 0 and <= 7 && sources.All(actor =>
                    actor is { Kind: RoomObjectKind.FixedEnemy, Id: 0x20, Subtype: 0, Flags: 0 }))
            {
                var group = new CardinalArcherGroup
                {
                    Actors = sources.Select((actor, index) => (actor, slot: index + 1))
                        .Where(entry => (defeated & (1 << entry.slot)) == 0)
                        .Select(entry => new CardinalArcher(entry.actor.FixedEnemyIn(room.Index), motion, (byte)entry.slot)).ToArray(),
                };
                return new(itemDrops: itemDrops, archery: new(group, motion, random, collision, archerContact));
            }
        }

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
                0x32 => new(keese: new KeeseFlock(motion, collision, random, edge, rule, defeated), itemDrops: itemDrops),
                0x31 => new(stalfos: new StalfosGroup(motion, collision, random, edge, rule, tileAllowed!, defeated,
                    stalfosBody!.Value)),
                0x43 => new(gels: new GelGroup(motion, random, edge, rule, tileAllowed!, defeated), itemDrops: itemDrops),
                _ => throw new InvalidOperationException("Unsupported random enemy admitted."),
            };
        if (fixedStalfos.Count != 0)
            return new(stalfos: StalfosGroup.AdmitFixed(motion, collision, random, fixedStalfos, defeated, stalfosBody), itemDrops: itemDrops);
        return new(keese: fixedKeese.Count == 0 ? null : new KeeseFlock(motion, collision, random, fixedKeese, defeated), itemDrops: itemDrops);
    }

    public bool TrySword(SwordBlade blade, WalkingPosition position, BodyContact body)
        => Keese?.TrySword(blade, position, body) ?? Stalfos?.TrySword(blade, position) ?? Gels?.TrySword(blade) ?? false;

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition position)
        => Keese?.TryContact(profile, link, position) ?? Stalfos?.TryContact(link, position) ?? Gels?.TryAttach(position) ?? false;

    /// <summary>Dispatch sword, body and projectile contact for the admitted room actors.</summary>
    internal void ResolveCombat(SwordBlade blade, WalkingPosition target, BodyContact? flyingBody, LinkVitality vitality,
        RoomWeaponContact weapon, bool darknutContactAllowed)
    {
        if (_archery is { } archery)
        {
            archery.Group.ResolveContacts(archery.Motion, archery.Body, blade, target, vitality);
            return;
        }
        if (Darknuts is { Count: > 0 } darknuts)
        {
            if (darknutContactAllowed)
                foreach (var darknut in darknuts)
                {
                    var impact = weapon.Strike(darknut, blade, target);
                    RoomWeaponContact.Touch(darknut, target, vitality, impact);
                }
            return;
        }
        if (SwordMoblins.Count > 0)
        {
            if (darknutContactAllowed)
                foreach (var moblin in SwordMoblins)
                {
                    var hit = moblin.ResolveSword(blade, target, weapon);
                    if (vitality.CanBeHit && moblin.ContactWith(target, hit) is { } contact)
                        vitality.QueueHit(contact);
                }
            return;
        }
        if (Keese is not null && flyingBody is null)
            return;
        if (blade.Damage != 0)
            TrySword(blade, target, flyingBody ?? default);
        TryContact(flyingBody ?? default, vitality, target);
    }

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
                    yield return new(0x43, actor.Position, actor.Defeat, (short)actor.Z);
        foreach (var actor in Archers)
            if (actor.Defeat.Age == 0)
                yield return new(0x20, actor.Position, actor.Defeat);
        foreach (var actor in Darknuts)
            if (actor.Defeat.Age == 0)
                yield return new(0x48, actor.Position, actor.Defeat);
        foreach (var actor in SwordMoblins)
            if (actor.Defeat.Age == 0)
                yield return new(0x4a, actor.Position, actor.Defeat);
    }

    internal void RememberDefeats(RoomEnemyMemory memory, byte room)
    {
        Keese?.RememberDefeats(memory, room, _itemDrops);
        Stalfos?.RememberDefeats(memory, room, _itemDrops);
        Gels?.RememberDefeats(memory, room, _itemDrops);
        _fixedVisit?.RememberDefeats(memory, room);
        if (_archery is { } archery)
            foreach (var actor in archery.Group.Actors)
            {
                actor.Defeat.Remember(memory, room);
                actor.Defeat.ConsumeDropRoll(archery.Random, _itemDrops, actor.Placement.Enemy);
            }
    }

    internal void OnSwordStarted()
    {
        Gels?.StartSwordSound();
        Stalfos?.OnSwordStarted();
    }

    /// <summary>Advance admitted actors once in native producer order.</summary>
    public void Tick(int frame, WalkingPosition target = default, ReadOnlySpan<byte> collision = default,
        bool pressed = false, byte angle = 0xff, bool visitKeeseClock = false,
        Func<byte, bool>? dropAvailable = null, Func<TileProducedDrop, bool>? allocateDrop = null,
        bool deferProjectiles = false)
    {
        if (visitKeeseClock)
            Keese?.Tick();
        else
            Keese?.Tick(frame);
        _fixedVisit?.Tick(target, collision, dropAvailable, allocateDrop);
        if (!deferProjectiles)
            _fixedVisit?.AdvanceLinkedParts();
        if (_archery is { } archery)
            archery.Group.Tick(archery.Motion, archery.Random, target, collision.IsEmpty ? archery.Collision.Tiles : collision,
                tickProjectiles: !deferProjectiles);
        Stalfos?.Tick(target, collision);
        if (!collision.IsEmpty)
            Gels?.Tick(target, collision, frame + 1, pressed, angle);
    }
}
