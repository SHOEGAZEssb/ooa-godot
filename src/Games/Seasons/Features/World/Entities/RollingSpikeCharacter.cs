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
    internal bool Leader { get; }
    internal override bool InitializationPending => !_initialized;
    internal override bool CollisionEnabled => !Leader && _initialized && base.CollisionEnabled;

    internal RollingSpikeCharacter(RoomObjectRecord source, RoomEntityManager world, OracleRoomData room,
        DancingDragonData.Roller roller, DancingDragonData.Segment? segment = null)
    {
        _world = world;
        _room = room;
        _roller = roller;
        _period = source.Var03;
        Leader = segment == null;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(source.Id, source.SubId);
        InitializeEnemy(new(source.X, source.Y + (segment?.Y ?? 0)), EnemyCharacterConfiguration.FromImported(definition),
            initialAnimation: segment?.Animation ?? 0, positionedOam: true);
        if (segment != null) SetCollisionRadii(6, segment.RadiusY);
        Visible = false;
        ZIndex = ObjectDrawPriority.FromVisible(0x82);
    }

    internal void UpdateFrame(RoomObjectRecord source, EnemyCombatSourceDescriptor combat)
    {
        if (!_initialized)
        {
            if (Leader && !_world.CanAllocateEnemies(_roller.Segments.Length)) return;
            _initialized = true;
            _world.Random.Next();
            Visible = !Leader;
            if (Leader)
                foreach (var segment in _roller.Segments)
                {
                    var child = new RollingSpikeCharacter(source, _world, _room, _roller, segment);
                    _children.Add(child);
                    _world.TryAllocateEnemy(_ => new RollingSpikeRoomEntity(child, source,
                        combat with { ObjectFlags = EnemyCombatSourceDescriptor.Uncounted }, _world));
                }
            return;
        }
        if (Leader)
        {
            var first = _children[0];
            float x = Mathf.Floor(first.Position.X) + (first._angle == ObjectAngle.Right ? 8 : -9);
            for (int i = 0; i < source.SubId + 2; i++)
                if (_room.GetTerrainInfo(new(x, Position.Y + _roller.ProbeY + i * 16)).Collision is > 0 and < 16)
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
            EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id, source.SubId).DamageQuarters,
            (_, _) => false, _ => false, (_, _) => { }, world.OnSoundRequested)), IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(placement, source);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) Entity.UpdateFrame(placement, source);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
