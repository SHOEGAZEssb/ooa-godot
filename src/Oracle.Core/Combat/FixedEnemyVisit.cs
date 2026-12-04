namespace Oracle.Core;

/// <summary>A supported fixed cohort sharing the native placement slots and RNG update order.</summary>
internal sealed class FixedEnemyVisit(OracleRandom random, RoomCollision room, Func<int, byte>? metatileAt,
    FixedEnemyVisit.Actor[] actors, ActorMotion actorMotion, BodyContact? archerBody)
{
    private RoomPartSlots _parts = new();
    private readonly RoomProjectiles _projectiles = new();

    internal readonly record struct Actor(DarknutPatrol? Darknut, TileDropProducer? Producer, bool Counted,
        SwordMoblin? Moblin = null, CardinalArcher? Archer = null, Tektite? Tektite = null, Moldorm? Moldorm = null, GroundOctorok? Octorok = null, BlueBladeTrap? BladeTrap = null, SpikedBeetle? Beetle = null, PolsVoice? Pols = null);

    internal IReadOnlyList<DarknutPatrol> Darknuts { get; } = actors
        .Where(actor => actor.Darknut is not null).Select(actor => actor.Darknut!).ToArray();
    internal IReadOnlyList<SwordMoblin> SwordMoblins { get; } = actors
        .Where(actor => actor.Moblin is not null).Select(actor => actor.Moblin!).ToArray();
    internal IReadOnlyList<Tektite> Tektites { get; } = actors
        .Where(actor => actor.Tektite is not null).Select(actor => actor.Tektite!).ToArray();
    internal IReadOnlyList<Moldorm> Moldorms { get; } = actors
        .Where(actor => actor.Moldorm is not null).Select(actor => actor.Moldorm!).ToArray();
    internal IReadOnlyList<CardinalArcher> Archers { get; } = actors
        .Where(actor => actor.Archer is not null).Select(actor => actor.Archer!).ToArray();
    internal IReadOnlyList<GroundOctorok> Octoroks { get; } = actors
        .Where(actor => actor.Octorok is not null).Select(actor => actor.Octorok!).ToArray();
    internal IReadOnlyList<BlueBladeTrap> BladeTraps { get; } = actors
        .Where(actor => actor.BladeTrap is not null).Select(actor => actor.BladeTrap!).ToArray();
    internal IReadOnlyList<SpikedBeetle> Beetles { get; } = actors
        .Where(actor => actor.Beetle is not null).Select(actor => actor.Beetle!).ToArray();
    internal IReadOnlyList<PolsVoice> PolsVoices { get; } = actors
        .Where(actor => actor.Pols is not null).Select(actor => actor.Pols!).ToArray();
    internal IEnumerable<EnemyArrow> Arrows => _projectiles.Arrows;
    internal IEnumerable<OctorokStone> Stones => _projectiles.Stones;
    internal IEnumerable<EnemyLootSource> LootSources()
    {
        foreach (var actor in actors)
        {
            if (actor.Darknut is { PuffAge: 0 } darknut)
                yield return new(0x48, darknut.Position, darknut.Defeat);
            if (actor.Moblin is { Defeat.Age: 0 } moblin)
                yield return new(0x4a, moblin.Position, moblin.Defeat);
            if (actor.Archer is { Defeat.Age: 0 } archer)
                yield return new(0x20, archer.Position, archer.Defeat);
            if (actor.Tektite is { Defeat.Age: 0 } tektite)
                yield return new(0x30, tektite.Position, tektite.Defeat, tektite.Z);
            if (actor.Moldorm is { Defeat.Age: 0 } moldorm)
                yield return new(0x4f, moldorm.Position, moldorm.Defeat);
            if (actor.Octorok is { Defeat.Age: 0 } octorok)
                yield return new(0x09, octorok.Position, octorok.Defeat);
            if (actor.Beetle is { Defeat.Age: 0 } beetle)
                yield return new(0x14, beetle.Position, beetle.Defeat, beetle.Z);
            if (actor.Pols is { Defeat.Age: 0 } pols)
                yield return new(0x23, pols.Position, pols.Defeat, pols.Z);
        }
    }

    internal void BindPartSlots(RoomPartSlots slots)
    {
        _parts = slots;
        _projectiles.BindSlots(slots);
    }

    internal void AdvanceParts(ReadOnlySpan<byte> collision)
    {
        foreach (var actor in SwordMoblins)
            actor.AdvanceLinkedPart(_parts);
        _projectiles.Tick(actorMotion, collision.IsEmpty ? room.Tiles : collision);
    }

    internal IReadOnlyList<TileDropProducer> Producers { get; } = actors
        .Where(actor => actor.Producer is not null).Select(actor => actor.Producer!).ToArray();

    // A Moldorm contributes its original placement and both active tail slots.
    // Deleting an item producer does not decrement the current room counter.
    internal int EnemyCount => Moldorms.Count(actor => actor.Visible) * 2 + actors.Count(actor =>
        actor.Counted && actor.Darknut?.CountsAsEnemy != false && actor.Moblin?.Defeat.CountsAsEnemy != false &&
        actor.Archer?.Defeat.CountsAsEnemy != false && actor.Tektite?.Defeat.CountsAsEnemy != false &&
        actor.Moldorm?.Defeat.CountsAsEnemy != false && actor.Octorok?.Defeat.CountsAsEnemy != false && actor.Beetle?.Defeat.CountsAsEnemy != false && actor.Pols?.Defeat.CountsAsEnemy != false);

    internal static FixedEnemyVisit? Admit(LayoutAddress address, IEnumerable<RoomObjectRecord> records, DarknutMotion? motion,
        RoomCollision collision, OracleRandom random, byte defeated, bool redArtwork, Func<int, byte>? metatileAt,
        ActorMotion actorMotion, SwordMoblinResources? moblin, BodyContact? archerBody, TektiteResources? tektite,
        SwordMoblinResources? redMoblin, EnemyRoomArrival arrival, Func<byte, bool>? tileAllowed, MoldormResources? moldorm, bool enableGroundOctoroks, bool enableBladeTraps, bool enableBeetles = false, bool enablePolsVoice = false)
    {
        var rows = records.ToArray();
        var sources = rows.Where(actor => actor.Kind is RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or
            RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop)
            .Select(Normalize).ToArray();
        var hasRandom = sources.Any(actor => actor.Kind == RoomObjectKind.RandomEnemy);
        if (sources.Length == 0 || sources.Any(actor => !Supported(actor)) ||
            hasRandom && rows.Any(actor => actor.Kind is RoomObjectKind.TilePart or RoomObjectKind.ParameterizedPart) ||
            sources.Sum(actor => (actor.Flags & 1) != 0 ? 0 : SlotCount(actor)) > 7 ||
            sources.Sum(SlotCount) > 16 ||
            !CanSpawnMoldorms(sources) ||
            sources.Any(actor => actor.Id == 0x20) && sources.Any(actor => actor.Id is not (0x20 or 0x4a)) ||
            sources.Any(actor => actor.Id == 0x30) && sources.Any(actor => actor.Id is not (0x30 or 0x4a)) ||
            sources.Any(actor => actor.Id == 0x4a) && sources.Any(actor => actor.Id is not (0x20 or 0x30 or 0x4a)))
            return null;

        var placement = hasRandom ? new RandomEnemyPlacement(random) : null;
        var actors = new List<Actor>(sources.Length);
        var ordinal = 0;
        foreach (var source in sources)
        {
            if (source.Kind == RoomObjectKind.RandomEnemy)
            {
                var rule = new RandomEnemyRule(address.Index, source.Flags, source.Id, source.Subtype);
                var spawns = placement!.PlaceGroupWithSlots(rule, arrival, address.Group >= 4, tileAllowed, defeated, ordinal);
                var expected = Enumerable.Range(ordinal + 1, rule.Count).Count(index => (defeated & (1 << index)) == 0);
                if (spawns.Length != expected)
                    return null; // No partial or falsely cleared encounter when a native placement cannot be reproduced.
                foreach (var (position, slot) in spawns)
                    actors.Add(new(null, null, true, Tektite: new(position, source.Subtype, tektite!, actorMotion, slot)));
                ordinal += rule.Count;
                continue;
            }

            var fixedSlot = (source.Flags & 1) == 0 ? (byte)++ordinal : (byte)0;
            if (fixedSlot != 0 && (defeated & (1 << fixedSlot)) != 0)
                continue;
            placement?.RememberPosition((byte)((source.Y & 0xf0) | (source.X >> 4)));
            var counted = (source.Flags & 2) == 0;
            var at = new WalkingPosition((ushort)(source.X << 8), (ushort)(source.Y << 8));
            actors.Add(source.Id switch
            {
                0x0e => new(null, null, counted, BladeTrap: new(at, actorMotion)),
                0x14 => new(null, null, counted, Beetle: new(at, actorMotion, fixedSlot)),
                0x23 => new(null, null, counted, Pols: new(at, actorMotion, fixedSlot)),
                0x59 => new(null, new(source.Subtype, at, fixedSlot), counted),
                0x48 => new(new(motion!, collision, at, random, source.Subtype, fixedSlot), null, counted),
                0x4a => new(null, null, counted, new(at, source.Subtype, (source.Subtype == 0 ? redMoblin : moblin)!,
                    actorMotion, random, fixedSlot)),
                0x30 => new(null, null, counted, Tektite: new(at, source.Subtype, tektite!, actorMotion, fixedSlot)),
                0x09 => new(null, null, counted, Octorok: new(at, actorMotion, fixedSlot)),
                0x4f => new(null, null, counted, Moldorm: new(at, moldorm!, actorMotion, fixedSlot)),
                _ => new(null, null, counted, Archer: new(source.FixedEnemyIn(address.Index), actorMotion, fixedSlot)),
            });
        }

        var visit = new FixedEnemyVisit(random, collision, metatileAt, actors.ToArray(), actorMotion, archerBody);
        visit.BindPartSlots(visit._parts);
        return visit;

        bool Supported(RoomObjectRecord actor)
        {
            if (actor.Kind == RoomObjectKind.RandomEnemy)
                return actor is { Id: 0x30, Subtype: <= 1 } && actor.Flags >> 5 != 0 && (actor.Flags & 0x1f) == 0 &&
                    actorMotion.Game == Game.Ages && arrival.Known && tileAllowed is not null && tektite is not null;
            return actor.Kind == RoomObjectKind.FixedEnemy && actor.Id switch
            {
                0x09 => enableGroundOctoroks && address.Group == 0 && actor is { Flags: 0, Subtype: 0 },
                0x0e => enableBladeTraps && address.Group is 4 or 5 && IsBlueBladeTrap(actor),
                0x14 => enableBeetles && address.Group is 4 or 5 && actor is { Flags: 0 or 1, Subtype: 0 },
                0x23 => enablePolsVoice && address.Group is 4 or 5 && actor is { Flags: 0, Subtype: 0 },
                0x59 => actor.Flags is 0 or 2 or 3 && actor.Subtype <= 0x0f,
                0x48 => actor.Flags == 0 && motion is not null && (actor.Subtype == 1 || actor.Subtype == 0 && redArtwork),
                0x20 => actor.Flags == 0 && actor.Subtype == 0 && actorMotion.Game == Game.Ages && archerBody is not null,
                0x30 => actor.Flags == 0 && actor.Subtype <= 1 && actorMotion.Game == Game.Ages && tektite is not null,
                0x4f => actor.Flags is 0 or 1 && actor.Subtype == 0 && actorMotion.Game == Game.Ages && moldorm is not null,
                0x4a => actor.Flags == 0 && (actor.Subtype == 1 && moblin is not null || actor.Subtype == 0 && redMoblin is not null),
                _ => false,
            };
        }
    }

    internal static bool IsBlueBladeTrap(RoomObjectRecord actor)
        => actor is { Kind: RoomObjectKind.FixedEnemy, Id: 0x0e, Flags: 2 or 3, Subtype: 1 };

    private static int SlotCount(RoomObjectRecord actor)
        => actor.Kind == RoomObjectKind.RandomEnemy ? actor.Flags >> 5 : 1;

    private static bool CanSpawnMoldorms(RoomObjectRecord[] sources)
    {
        var count = sources.Count(actor => actor.Id == 0x4f);
        // A spawner needs three free native slots before it can delete itself.
        // Enemy mixes that depend on the precise slot/RNG order are not admitted yet.
        return count == 0 || count == 1 && sources.Length <= 13 &&
            sources.All(actor => actor.Id is 0x4f or 0x59);
    }

    // Ages op $fa creates the same fixed $59 actor but never increments the enemy count.
    // Bit 0 skips the native placement-bit cursor (the object still spawns).
    private static RoomObjectRecord Normalize(RoomObjectRecord actor)
        => actor is { Kind: RoomObjectKind.ItemDrop, Flags: 0 or 2 or 3 }
            ? actor with { Kind = RoomObjectKind.FixedEnemy, Id = 0x59, Subtype = actor.Id, Flags = (byte)(actor.Flags | 2) }
            : actor;

    internal void Tick(WalkingPosition target, ReadOnlySpan<byte> collision,
        Func<byte, bool>? dropAvailable, Func<TileProducedDrop, bool>? allocateDrop, bool initializeOnly = false)
    {
        if (collision.IsEmpty)
            collision = room.Tiles;
        foreach (var actor in actors)
        {
            if (initializeOnly && AlreadyInitialized(actor))
                continue;
            if (actor.Producer is { } producer)
            {
                var tile = metatileAt?.Invoke(producer.Cell) ?? 0;
                if (!initializeOnly && metatileAt is not null && dropAvailable is not null && allocateDrop is not null)
                    producer.Tick(random, tile, dropAvailable, allocateDrop);
                else
                    producer.Initialize(random, tile);
            }
            else if (actor.Moblin is { } moblin)
            {
                moblin.Tick(target, collision, _parts);
            }
            else if (actor.Archer is { } archer)
            {
                archer.Tick(random, target, collision);
                if (archer.ArrowRequested)
                    _projectiles.SpawnArrow(archer.Position, archer.Angle);
            }
            else if (actor.Octorok is { } octorok)
            {
                octorok.Tick(random, target, collision);
                if (octorok.StoneRequested)
                    _projectiles.SpawnStone(octorok.Position, octorok.Angle);
            }
            else if (actor.BladeTrap is { } trap)
            {
                trap.Tick(random, target, collision);
            }
            else if (actor.Beetle is { } beetle)
            {
                beetle.Tick(random, target, collision);
            }
            else if (actor.Pols is { } pols)
            {
                pols.Tick(random, target, collision);
            }
            else if (actor.Tektite is { } hopper)
            {
                hopper.Tick(random, target, collision);
            }
            else if (actor.Moldorm is { } moldorm)
            {
                moldorm.Tick(random, collision);
            }
            else if (actor.Darknut is { } darknut)
                darknut.Tick(target, collision);
        }

        static bool AlreadyInitialized(Actor actor) =>
            actor.Moblin is { State: not 0 } || actor.Archer is { State: not 0 } ||
            actor.Octorok is { State: not 0 } || actor.BladeTrap is { State: not 0 } ||
            actor.Beetle is { State: not 0 } || actor.Pols is { State: not 0 } ||
            actor.Tektite is { State: not 0 } || actor.Moldorm is { State: not 0 } || actor.Darknut is { State: not 0 };
    }

    internal void ResolveCombat(SwordBlade blade, WalkingPosition target, LinkVitality vitality,
        RoomWeaponContact weapon, bool swordEnemyContactAllowed, ShieldGuard? shield, BombBlast? blast, byte? activeRing = null)
    {
        // Original collision order: each body in enemy slot order, then each part in part slot order.
        foreach (var actor in actors)
        {
            if (actor.Archer is { } archer && archerBody is { } profile)
            {
                if (blade.Damage == 0 || !archer.TrySword(blade, target, profile))
                    archer.TryContact(profile, vitality, target);
            }
            else if (swordEnemyContactAllowed && actor.Darknut is { } darknut)
            {
                var impact = weapon.Strike(darknut, blade, target);
                RoomWeaponContact.Touch(darknut, target, vitality, impact);
            }
            else if (swordEnemyContactAllowed && actor.Tektite is { } hopper)
            {
                if (!hopper.TrySword(blade, target) && vitality.CanBeHit && hopper.ContactWith(target) is { } hit)
                    vitality.QueueHit(hit);
            }
            else if (swordEnemyContactAllowed && actor.BladeTrap is { } trap)
                trap.TryContact(target, vitality, activeRing);
            else if (swordEnemyContactAllowed && actor.Beetle is { } beetle)
                beetle.ResolveCombat(blade, target, vitality, shield);
            else if (actor.Pols is { } pols)
                pols.ResolveCombat(target, vitality, blast);
            else if (swordEnemyContactAllowed && actor.Octorok is { } octorok)
                octorok.ResolveCombat(blade, target, vitality);
            else if (swordEnemyContactAllowed && actor.Moldorm is { } moldorm)
            {
                if (!moldorm.TrySword(blade, target))
                    moldorm.TryContact(target, vitality);
            }
            else if (swordEnemyContactAllowed && actor.Moblin is { } moblin)
            {
                if (!moblin.StrikeBody(blade, target) && vitality.CanBeHit && moblin.BodyContactWith(target) is { } body)
                    vitality.QueueHit(body);
            }
        }

        for (var slot = 0; slot < RoomPartSlots.Capacity; slot++)
        {
            SwordMoblin? owner = null;
            if (swordEnemyContactAllowed)
                for (var index = 0; index < SwordMoblins.Count && owner is null; index++)
                    if (SwordMoblins[index].SwordSlot == slot)
                        owner = SwordMoblins[index];
            if (owner is not null)
            {
                if (!owner.StrikeSword(blade, target, weapon) && vitality.CanBeHit && owner.SwordContactWith(target) is { } sword)
                    vitality.QueueHit(sword);
            }
            else
                _projectiles.CheckContactAt(slot, blade, target, vitality, actorMotion, shield);
        }
    }

    internal void RememberDefeats(RoomEnemyMemory memory, byte room, ItemDropRules? itemDrops)
    {
        foreach (var actor in actors)
        {
            if (actor.Producer is { RememberDefeat: true } producer)
                memory.Defeat(room, producer.RoomSlot);
            if (actor.Darknut is { PuffAge: 0 } darknut)
                memory.Defeat(room, darknut.RoomSlot);
            if (actor.Moblin is { } moblin)
            {
                moblin.Defeat.Remember(memory, room);
                moblin.Defeat.ConsumeDropRoll(random, itemDrops, 0x4a);
            }
            if (actor.Tektite is { } tektite)
            {
                tektite.Defeat.Remember(memory, room);
                tektite.Defeat.ConsumeDropRoll(random, itemDrops, 0x30);
            }
            if (actor.Moldorm is { } moldorm)
            {
                moldorm.Defeat.Remember(memory, room);
                moldorm.Defeat.ConsumeDropRoll(random, itemDrops, 0x4f);
            }
            if (actor.Octorok is { } octorok)
            {
                octorok.Defeat.Remember(memory, room);
                octorok.Defeat.ConsumeDropRoll(random, itemDrops, 0x09);
            }
            if (actor.Beetle is { } beetle)
            {
                beetle.Defeat.Remember(memory, room);
                beetle.Defeat.ConsumeDropRoll(random, itemDrops, 0x14);
            }
            if (actor.Pols is { } pols)
            {
                pols.Defeat.Remember(memory, room);
                pols.Defeat.ConsumeDropRoll(random, itemDrops, 0x23);
            }
            if (actor.Archer is { } archer)
            {
                archer.Defeat.Remember(memory, room);
                archer.Defeat.ConsumeDropRoll(random, itemDrops, archer.Placement.Enemy);
            }
        }
    }
}
