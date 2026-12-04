namespace Oracle.Core;

/// <summary>Room-local actor admission from resolved object records, without a room-specific factory.</summary>
public sealed class RoomEnemyActors
{
    private RoomEnemyActors(KeeseFlock? keese = null, StalfosGroup? stalfos = null, GelGroup? gels = null,
        ItemDropRules? itemDrops = null, bool hasUnsupportedEnemies = false,
        FixedEnemyVisit? fixedVisit = null)
        => (Keese, Stalfos, Gels, _itemDrops, HasUnsupportedEnemies, _fixedVisit) =
            (keese, stalfos, gels, itemDrops, hasUnsupportedEnemies, fixedVisit);

    private readonly ItemDropRules? _itemDrops;
    private readonly FixedEnemyVisit? _fixedVisit;
    public KeeseFlock? Keese { get; }
    public StalfosGroup? Stalfos { get; }
    public GelGroup? Gels { get; }
    public IReadOnlyList<DarknutPatrol> Darknuts => _fixedVisit?.Darknuts ?? [];
    public IReadOnlyList<Tektite> Tektites => _fixedVisit?.Tektites ?? [];
    public IReadOnlyList<SwordMoblin> SwordMoblins => _fixedVisit?.SwordMoblins ?? [];
    public IReadOnlyList<Moldorm> Moldorms => _fixedVisit?.Moldorms ?? [];
    public IReadOnlyList<CardinalArcher> Archers => _fixedVisit?.Archers ?? [];
    public IReadOnlyList<GroundOctorok> Octoroks => _fixedVisit?.Octoroks ?? [];
    public IReadOnlyList<BlueBladeTrap> BladeTraps => _fixedVisit?.BladeTraps ?? [];
    public IReadOnlyList<SpikedBeetle> Beetles => _fixedVisit?.Beetles ?? [];
    public IReadOnlyList<PolsVoice> PolsVoices => _fixedVisit?.PolsVoices ?? [];
    public IEnumerable<OctorokStone> OctorokStones => _fixedVisit?.Stones ?? [];
    public IEnumerable<EnemyArrow> Arrows => _fixedVisit?.Arrows ?? [];
    internal void BindPartSlots(RoomPartSlots slots) => _fixedVisit?.BindPartSlots(slots);

    internal void InitializeForScroll(int frame, WalkingPosition target, ReadOnlySpan<byte> collisions)
    {
        Keese?.InitializeForScroll(frame);
        Stalfos?.InitializeForScroll(target, collisions);
        Gels?.InitializeForScroll(target, collisions, frame);
        _fixedVisit?.Tick(target, collisions, null, null, initializeOnly: true);
    }

    internal void TickProjectiles(ReadOnlySpan<byte> collision) => _fixedVisit?.AdvanceParts(collision);

    public IReadOnlyList<TileDropProducer> TileDropProducers => _fixedVisit?.Producers ?? [];
    public bool HasUnsupportedEnemies { get; }
    public LinkRestrictions Restrictions => Gels?.Restrictions ?? LinkRestrictions.None;

    /// <summary>Only publish a count when every native enemy producer can be represented.</summary>
    public int? EnemyCount => HasUnsupportedEnemies ? null : Keese?.EnemyCount ?? Stalfos?.EnemyCount ?? Gels?.EnemyCount ?? _fixedVisit?.EnemyCount ?? 0;

    public static RoomEnemyActors Admit(LayoutAddress room, IEnumerable<RoomObjectRecord> objects, ActorMotion motion,
        RoomCollision collision, OracleRandom random, ScreenEdge? incomingDirection = null, byte defeated = 0,
        Func<byte, bool>? tileAllowed = null, BodyContact? stalfosBody = null, ItemDropRules? itemDrops = null, DarknutCapture? darknut = null, bool hasRedDarknut = false,
        Func<int, byte>? metatileAt = null, BodyContact? archerBody = null, SwordMoblinResources? swordMoblin = null, TektiteResources? tektite = null, SwordMoblinResources? redMoblin = null, byte? warpArrivalTile = null, MoldormResources? moldorm = null, bool enableGroundOctoroks = false, bool enableBladeTraps = false, bool enableBeetles = false, bool enablePolsVoice = false)
    {
        var arrival = warpArrivalTile is { } tile ? EnemyRoomArrival.FromWarp(tile) :
            incomingDirection is { } direction ? EnemyRoomArrival.FromScroll(direction) : default;
        var records = objects.ToArray();
        // Side-view visits currently run the common flying actors only.
        // Leave encounters with unsupported producers intact rather than showing a partial flock.
        if (room.Group >= 6 && records.Any(actor => actor.Kind is
                RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or
                RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop && !IsOrdinarySideViewKeese(actor)))
            return new(hasUnsupportedEnemies: true);
        if (FixedEnemyVisit.Admit(room, records, motion.Game == Game.Seasons ? darknut?.Motion : null,
                collision, random, defeated, hasRedDarknut, metatileAt, motion, swordMoblin, archerBody, tektite, redMoblin, arrival, tileAllowed, moldorm, enableGroundOctoroks, enableBladeTraps, enableBeetles, enablePolsVoice) is { } fixedVisit)
            return new(itemDrops: itemDrops, fixedVisit: fixedVisit);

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
                randomGroup is null && arrival.Known &&
                (actor.Id == 0x32 && (actor.Flags & 4) != 0 ||
                    room.Group is 4 or 5 && (actor.Flags & 7) == 0 && tileAllowed is not null &&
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
            return new(hasUnsupportedEnemies: true, fixedVisit: AdmitNonCountingHazards());
        if (randomGroup is { } rule)
            return rule.Enemy switch
            {
                0x32 => new(keese: new KeeseFlock(motion, collision, random, arrival, rule, room.Group >= 4, defeated), itemDrops: itemDrops),
                0x31 => new(stalfos: new StalfosGroup(motion, collision, random, arrival, rule, tileAllowed!, defeated,
                    stalfosBody!.Value)),
                0x43 => new(gels: new GelGroup(motion, random, arrival, rule, tileAllowed!, defeated), itemDrops: itemDrops),
                _ => throw new InvalidOperationException("Unsupported random enemy admitted."),
            };
        if (fixedStalfos.Count != 0)
            return new(stalfos: StalfosGroup.AdmitFixed(motion, collision, random, fixedStalfos, defeated, stalfosBody), itemDrops: itemDrops);
        return new(keese: fixedKeese.Count == 0 ? null : new KeeseFlock(motion, collision, random, fixedKeese, defeated), itemDrops: itemDrops);

        // Non-counting hazards have independent player targeting and no ongoing RNG decisions.
        // They still work in partially supported rooms, without reporting the room cleared.
        FixedEnemyVisit? AdmitNonCountingHazards()
            => enableBladeTraps && room.Group is 4 or 5
                ? FixedEnemyVisit.Admit(room, records.Where(FixedEnemyVisit.IsBlueBladeTrap),
                    null, collision, random, 0, false, null, motion, null, null, null, null,
                    arrival, null, null, enableGroundOctoroks: false, enableBladeTraps: true)
                : null;

    }

    private static bool IsOrdinarySideViewKeese(RoomObjectRecord actor)
        => actor is { Id: 0x32, Subtype: 0 } && actor.Kind switch
        {
            RoomObjectKind.FixedEnemy => actor.Flags == 0,
            RoomObjectKind.RandomEnemy => (actor.Flags & 0x1f) == 4 && actor.Flags >> 5 != 0,
            _ => false,
        };

    public bool TrySword(SwordBlade blade, WalkingPosition position, BodyContact body)
        => Keese?.TrySword(blade, position, body) ?? Stalfos?.TrySword(blade, position) ?? Gels?.TrySword(blade) ?? false;

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition position)
        => Keese?.TryContact(profile, link, position) ?? Stalfos?.TryContact(link, position) ?? Gels?.TryAttach(position) ?? false;

    /// <summary>Dispatch sword, body and projectile contact for the admitted room actors.</summary>
    internal void ResolveCombat(SwordBlade blade, WalkingPosition target, BodyContact? flyingBody, LinkVitality vitality,
        RoomWeaponContact weapon, bool darknutContactAllowed, ShieldGuard? shield = null, BombBlast? blast = null, byte? activeRing = null)
    {
        if (_fixedVisit is { } fixedVisit)
        {
            fixedVisit.ResolveCombat(blade, target, vitality, weapon, darknutContactAllowed, shield, blast, activeRing);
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
        if (_fixedVisit is { } fixedVisit)
            foreach (var loot in fixedVisit.LootSources())
                yield return loot;
    }

    internal void RememberDefeats(RoomEnemyMemory memory, byte room)
    {
        Keese?.RememberDefeats(memory, room, _itemDrops);
        Stalfos?.RememberDefeats(memory, room, _itemDrops);
        Gels?.RememberDefeats(memory, room, _itemDrops);
        _fixedVisit?.RememberDefeats(memory, room, _itemDrops);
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
            _fixedVisit?.AdvanceParts(collision);
        Stalfos?.Tick(target, collision);
        if (!collision.IsEmpty)
            Gels?.Tick(target, collision, frame + 1, pressed, angle);
    }
}
