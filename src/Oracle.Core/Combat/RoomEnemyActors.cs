namespace Oracle.Core;

/// <summary>Room-local actor admission from resolved object records, without a room-specific factory.</summary>
public sealed class RoomEnemyActors
{
    private RoomEnemyActors(KeeseFlock? keese = null, StalfosGroup? stalfos = null, GelGroup? gels = null,
        ulong? gelDropProbability = null, bool hasUnsupportedEnemies = false,
        IReadOnlyList<DarknutPatrol>? darknuts = null)
        => (Keese, Stalfos, Gels, _gelDropProbability, HasUnsupportedEnemies, Darknuts) =
            (keese, stalfos, gels, gelDropProbability, hasUnsupportedEnemies, darknuts ?? []);

    private readonly ulong? _gelDropProbability;

    public KeeseFlock? Keese { get; }
    public StalfosGroup? Stalfos { get; }
    public GelGroup? Gels { get; }
    public IReadOnlyList<DarknutPatrol> Darknuts { get; }
    public bool HasUnsupportedEnemies { get; }
    public LinkRestrictions Restrictions => Gels?.Restrictions ?? LinkRestrictions.None;

    /// <summary>Only publish a count when every native enemy producer can be represented.</summary>
    public int? EnemyCount => HasUnsupportedEnemies ? null : Keese?.EnemyCount ?? Stalfos?.EnemyCount ?? Gels?.EnemyCount ?? Darknuts.Count(darknut => darknut.CountsAsEnemy);

    public static RoomEnemyActors Admit(LayoutAddress room, IEnumerable<RoomObjectRecord> objects, ActorMotion motion,
        RoomCollision collision, OracleRandom random, ScreenEdge? incomingDirection = null, byte defeated = 0,
        Func<byte, bool>? tileAllowed = null, BodyContact? stalfosBody = null, ulong? gelDropProbability = null,
        ulong? stalfosDropProbability = null, DarknutCapture? darknut = null, bool hasRedDarknut = false)
    {
        var records = objects.ToArray();
        if (motion.Game == Game.Seasons && darknut is not null &&
            TryAdmitDarknut(records, darknut, collision, random, defeated, hasRedDarknut) is { } darknutRoom)
            return darknutRoom;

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

    private static RoomEnemyActors? TryAdmitDarknut(RoomObjectRecord[] records, DarknutCapture capture,
        RoomCollision collision, OracleRandom random, byte defeated, bool hasRedDarknut)
    {
        var enemies = records.Where(actor => actor.Kind is RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or
            RoomObjectKind.ParameterizedEnemy or RoomObjectKind.ItemDrop).ToArray();
        if (enemies is [{ Kind: RoomObjectKind.FixedEnemy, Id: 0x59, Subtype: 8, Flags: 0 },
                { Kind: RoomObjectKind.FixedEnemy, Id: 0x48, Subtype: 1, Flags: 0 } guarded])
            return new(darknuts: (defeated & (1 << 2)) == 0 ? [Create(guarded, 2, (defeated & 2) == 0)] : []);
        if (!hasRedDarknut || enemies.Length is 0 or > 7 || enemies.Any(actor => actor is not
                { Kind: RoomObjectKind.FixedEnemy, Id: 0x48, Subtype: 0, Flags: 0 }))
            return null;
        return new(darknuts: enemies.Select((actor, index) => (actor, slot: index + 1))
            .Where(item => (defeated & (1 << item.slot)) == 0)
            .Select(item => Create(item.actor, (byte)item.slot, false)).ToArray());

        DarknutPatrol Create(RoomObjectRecord actor, byte slot, bool leadingProducer)
            => new(capture.Motion, collision, new((ushort)(actor.X << 8), (ushort)(actor.Y << 8)),
                random, leadingProducer, actor.Subtype, slot);
    }

    public bool TrySword(SwordBlade blade, WalkingPosition position, BodyContact body)
        => Keese?.TrySword(blade, position, body) ?? Stalfos?.TrySword(blade, position) ?? Gels?.TrySword(blade) ?? false;

    public bool TryContact(BodyContact profile, LinkVitality link, WalkingPosition position)
        => Keese?.TryContact(profile, link, position) ?? Stalfos?.TryContact(link, position) ?? Gels?.TryAttach(position) ?? false;

    internal void RememberDefeats(RoomEnemyMemory memory, byte room, ulong? keeseDropProbability = null)
    {
        Keese?.RememberDefeats(memory, room, keeseDropProbability);
        Stalfos?.RememberDefeats(memory, room);
        Gels?.RememberDefeats(memory, room, _gelDropProbability);
        foreach (var darknut in Darknuts)
            if (darknut.PuffAge == 0)
                memory.Defeat(room, darknut.RoomSlot);
    }

    internal void OnSwordStarted()
    {
        Gels?.StartSwordSound();
        Stalfos?.OnSwordStarted();
    }

    /// <summary>Advance admitted actors once in native producer order.</summary>
    public void Tick(int frame, WalkingPosition target = default, ReadOnlySpan<byte> collision = default,
        bool pressed = false, byte angle = 0xff, bool visitKeeseClock = false)
    {
        if (visitKeeseClock)
            Keese?.Tick();
        else
            Keese?.Tick(frame);
        foreach (var darknut in Darknuts)
            darknut.Tick(target, collision);
        Stalfos?.Tick(target, collision);
        if (!collision.IsEmpty)
            Gels?.Tick(target, collision, frame + 1, pressed, angle);
    }
}
