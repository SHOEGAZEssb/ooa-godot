namespace Oracles;

// ENEMY $0f. The leader probes the entire span before any segment moves.
internal sealed partial class RollingSpikeCharacter : EnemyCharacter
{
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly DancingDragonData.Roller _roller;
    private readonly int _period;
    private readonly List<RollingSpikeCharacter> _children = [];
    private int _angle = ObjectAngle.Right, _remaining;
    private bool _initialized, _rolling;
    private enum Role { Spawner, Controller, Segment }
    private readonly Role _role;
    internal bool Leader => _role != Role.Segment;
    internal int NativeSubId { get; }
    internal int NativeState => !_initialized ? 0 : _role == Role.Spawner ? 1 : _rolling ? 9 : 8;
    internal override bool InitializationPending => !_initialized;
    internal override bool CollisionEnabled => !Leader && _initialized && base.CollisionEnabled;

    internal RollingSpikeCharacter(RoomObjectRecord source, RoomEntityManager world, OracleRoomData room,
        DancingDragonData.Roller roller, DancingDragonData.Segment? segment = null, bool controller = false)
    {
        _world = world;
        _room = room;
        _roller = roller;
        _period = source.Var03;
        _role = segment != null ? Role.Segment : controller ? Role.Controller : Role.Spawner;
        NativeSubId = _role == Role.Spawner ? source.SubId : _role == Role.Controller ? 8 : 9;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(source.Id, source.SubId);
        InitializeEnemy(new(source.X, source.Y + (segment?.Y ?? 0)), EnemyCharacterConfiguration.FromImported(definition),
            initialAnimation: segment?.Animation ?? 0, positionedOam: true, deferNativeInitialization: true);
        if (segment != null) SetCollisionRadii(6, segment.RadiusY);
        Visible = segment != null;
        ZIndex = ObjectDrawPriority.FromVisible(0x82);
    }

    internal void UpdateFrame(RoomObjectRecord source, EnemyCombatSourceDescriptor combat)
    {
        if (IsDead) return;
        if (!_initialized)
        {
            _initialized = true;
            ConsumeNativeStandardInit(_world.Random);
            // spawned controller/segments have their own state-zero visit.
            if (_role != Role.Spawner) return;
        }
        if (_role == Role.Spawner)
        {
            // The original placement keeps its slot until all allocations are
            // complete. Its replacement controller is uncounted; segments use
            // the normal counted allocation, and the placement deletes silently.
            if (!_world.CanAllocateEnemies(_roller.Segments.Length + 1)) return;
            var controller = new RollingSpikeCharacter(source, _world, _room, _roller, controller: true);
            _world.TryAllocateEnemy(_ => new RollingSpikeRoomEntity(controller, source,
                combat with { SubId = 8, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted, KillableEnemyIndex = 0 }, _world));
            foreach (var segment in _roller.Segments)
            {
                var child = new RollingSpikeCharacter(source, _world, _room, _roller, segment);
                controller._children.Add(child);
                _world.TryAllocateEnemy(_ => new RollingSpikeRoomEntity(child, source,
                    combat with { SubId = 9, ObjectFlags = 0, KillableEnemyIndex = 0 }, _world));
            }
            if (combat.CountsAsEnemy) _world.RetainPlacementCount(combat.ObjectFlags);
            Finish();
            return;
        }
        if (Leader)
        {
            var first = _children[0];
            // State $08 establishes the probe's Y once, then every visit
            // copies the first segment's xh without changing its own xl.
            if (!_rolling) { Position += new Vector2(0, _roller.ProbeY); _rolling = true; }
            Position = new(Mathf.Floor(first.Position.X) + Position.X - Mathf.Floor(Position.X), Position.Y);
            float x = Mathf.Floor(Position.X) + (first._angle == ObjectAngle.Right ? 8 : -9);
            for (int i = 0; i < source.SubId + 2; i++)
                if (_room.GetTerrainInfo(new(x, Position.Y + i * 16)).Collision is > 0 and < 16)
                {
                    foreach (var child in _children) child._remaining = 1;
                    break;
                }
            return;
        }
        // subid $09 starts the animation one update before applying speed.
        if (!_rolling)
        {
            _rolling = true;
            _remaining = _period;
            AdvanceAnimation();
            return;
        }
        if (--_remaining == 0)
        {
            _remaining = _period;
            _angle ^= ObjectAngle.HalfTurn;
        }
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speedc0, _angle).PrecisePosition;
        AdvanceAnimation();
    }
}

internal sealed class RollingSpikeRoomEntity(RollingSpikeCharacter actor, RoomObjectRecord placement,
    EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<RollingSpikeCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, actor,
            EnemyDefinitionDatabase.For(source.AssetRoot).Get(placement.Id, placement.SubId).DamageQuarters,
            (_, _) => false, _ => false, (_, _) => { }, world.OnSoundRequested,
            deathPuffAllowed: () => false, completedOutcome: () => RoomEnemyOutcome.SilentDeletion(false), dropsItem: false)), IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(placement, source);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) Entity.UpdateFrame(placement, source);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
