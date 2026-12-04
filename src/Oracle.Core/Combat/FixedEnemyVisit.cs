namespace Oracle.Core;

/// <summary>A supported fixed cohort sharing the native placement slots and RNG update order.</summary>
internal sealed class FixedEnemyVisit(OracleRandom random, RoomCollision room, Func<int, byte>? metatileAt, FixedEnemyVisit.Actor[] actors)
{
    private RoomPartSlots _parts = new();

    internal readonly record struct Actor(DarknutPatrol? Darknut, TileDropProducer? Producer, bool Counted, SwordMoblin? Moblin = null);

    internal IReadOnlyList<DarknutPatrol> Darknuts { get; } = actors
        .Where(actor => actor.Darknut is not null).Select(actor => actor.Darknut!).ToArray();
    internal IReadOnlyList<SwordMoblin> SwordMoblins { get; } = actors
        .Where(actor => actor.Moblin is not null).Select(actor => actor.Moblin!).ToArray();
    internal void BindPartSlots(RoomPartSlots slots) => _parts = slots;
    internal void AdvanceLinkedParts()
    {
        foreach (var actor in SwordMoblins)
            actor.AdvanceLinkedPart(_parts);
    }

    internal IReadOnlyList<TileDropProducer> Producers { get; } = actors
        .Where(actor => actor.Producer is not null).Select(actor => actor.Producer!).ToArray();

    // Deleting an item producer does not decrement the current room counter.
    internal int EnemyCount => actors.Count(actor => actor.Counted && actor.Darknut?.CountsAsEnemy != false && actor.Moblin?.Defeat.CountsAsEnemy != false);

    internal static FixedEnemyVisit? Admit(IEnumerable<RoomObjectRecord> records, DarknutMotion? motion,
        RoomCollision collision, OracleRandom random, byte defeated, bool redArtwork, Func<int, byte>? metatileAt, ActorMotion actorMotion, SwordMoblinResources? moblin)
    {
        var sources = records.Where(actor => actor.Kind is RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or
            RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop)
            .Select(Normalize).ToArray();
        if (sources.Length is 0 or > 7 || sources.Any(actor => actor.Kind != RoomObjectKind.FixedEnemy ||
                !Supported(actor)) || sources.Any(actor => actor.Id == 0x4a) && sources.Any(actor => actor.Id != 0x4a))
            return null;

        var actors = new List<Actor>(sources.Length);
        for (var index = 0; index < sources.Length; index++)
        {
            var source = sources[index];
            var slot = (byte)(index + 1);
            if ((defeated & (1 << slot)) != 0)
                continue;
            var counted = (source.Flags & 2) == 0;
            var position = new WalkingPosition((ushort)(source.X << 8), (ushort)(source.Y << 8));
            actors.Add(source.Id switch
            {
                0x59 => new(null, new(source.Subtype, position, slot), counted),
                0x48 => new(new(motion!, collision, position, random, source.Subtype, slot), null, counted),
                _ => new(null, null, counted, new(position, source.Subtype, moblin!, actorMotion, random, slot)),
            });
        }

        return new(random, collision, metatileAt, actors.ToArray());

        bool Supported(RoomObjectRecord actor) => actor.Id switch
        {
            0x59 => actor.Flags is 0 or 2 && actor.Subtype <= 0x0f,
            0x48 => actor.Flags == 0 && motion is not null && (actor.Subtype == 1 || actor.Subtype == 0 && redArtwork),
            0x4a => actor.Flags == 0 && moblin is not null && actor.Subtype == 1,
            _ => false,
        };
    }

    // Ages op $fa creates the same fixed $59 actor but never increments the enemy count.
    // Flags that bypass the native placement-bit cursor are not admitted yet.
    private static RoomObjectRecord Normalize(RoomObjectRecord actor)
        => actor is { Kind: RoomObjectKind.ItemDrop, Flags: 0 or 2 }
            ? actor with { Kind = RoomObjectKind.FixedEnemy, Id = 0x59, Subtype = actor.Id, Flags = 2 }
            : actor;

    internal void Tick(WalkingPosition target, ReadOnlySpan<byte> collision,
        Func<byte, bool>? dropAvailable, Func<TileProducedDrop, bool>? allocateDrop)
    {
        foreach (var actor in actors)
        {
            if (actor.Producer is { } producer)
            {
                var tile = metatileAt?.Invoke(producer.Cell) ?? 0;
                if (metatileAt is not null && dropAvailable is not null && allocateDrop is not null)
                    producer.Tick(random, tile, dropAvailable, allocateDrop);
                else
                    producer.Initialize(random, tile);
            }
            else if (actor.Moblin is { } moblin)
                moblin.Tick(target, collision.IsEmpty ? room.Tiles : collision, _parts);
            else
                actor.Darknut!.Tick(target, collision);
        }
    }

    internal void RememberDefeats(RoomEnemyMemory memory, byte room)
    {
        foreach (var actor in actors)
        {
            if (actor.Producer is { RememberDefeat: true } producer)
                memory.Defeat(room, producer.RoomSlot);
            if (actor.Darknut is { PuffAge: 0 } darknut)
                memory.Defeat(room, darknut.RoomSlot);
            if (actor.Moblin is { } moblin)
                moblin.Defeat.Remember(memory, room);
        }
    }
}
