namespace Oracles;

// ENEMY $46 children consume enemy slots without holding the boss shutters.
internal sealed partial class GohmaGelCharacter : EnemyCharacter
{
    private readonly GohmaCharacter _parent;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly int _variant;
    private int _angle, _wait, _z, _speedZ;
    private bool _initialized, _landed;
    private Vector2 _target;
    internal int ZHigh => _z >> 8;
    internal override bool InitializationPending => !_initialized;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;

    internal GohmaGelCharacter(GohmaCharacter parent, RoomEntityManager world, OracleRoomData room, int variant)
    {
        _parent = parent;
        _room = room;
        _world = world;
        _variant = variant;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.GohmaGel, variant);
        InitializeEnemy(parent.Position, EnemyCharacterConfiguration.FromImported(definition), positionedOam: true);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.ScreenBoundary);
        ZIndex = ObjectDrawPriority.FromVisible(0xc1);
    }

    internal void Retire() => _parent.Children--;

    internal void UpdateFrame(RoomEntityFrame frame)
    {
        if (_parent.Health == 0) { Finish(); return; }
        if (IsDead || BeginFrame()) return;
        if (!_initialized)
        {
            _initialized = true;
            _world.Random.Next();
            _speedZ = -0x100;
            _angle = _world.Random.Next().Value & 31;
            return;
        }
        if (!_landed)
        {
            _landed = OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 14);
            if (!_landed) Move(ObjectSpeed.Speedc0);
            return;
        }
        AdvanceAnimation();
        var target = frame.EnemyTarget ?? frame.Player.Position;
        if (_variant is 0 or 2)
        {
            if (_wait > 0 && --_wait != 0) return;
            if (_speedZ == 0 && _z == 0)
            {
                _speedZ = -0x180;
                _angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
            }
            if (!OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 12)) Move(ObjectSpeed.Speed100);
            else { _wait = (_world.Random.Next().Value & 7) < 3 ? 1 : 48; _speedZ = 0; }
            return;
        }
        if (_wait == 0)
        {
            _target = target;
            _angle = _variant == 1 ? _world.Random.Next().Value & 31 :
                (OracleObjectMovement.Shared.RelativeAngle(Position, target) + ((_world.Random.Next().Value & 1) == 0 ? 4 : -4)) & 31;
            _wait = _variant == 1 ? 60 : 90;
        }
        if (_variant == 1 && _wait < 60) _angle = OracleObjectMovement.Shared.RelativeAngle(Position, _target);
        _wait--;
        Move(ObjectSpeed.Speedc0);
    }

    private void Move(int speed)
    {
        var next = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), speed, _angle).PrecisePosition;
        if (_room.IsSolid(next)) _angle ^= ObjectAngle.HalfTurn;
        else Position = next;
    }
}

internal sealed class GohmaGelRoomEntity(GohmaGelCharacter actor, int variant, RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<GohmaGelCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(new(world.AssetRoot, SeasonsEnemyId.GohmaGel, variant,
            ObjectCollisionDatabase.For(world.AssetRoot).EnemyMode(SeasonsEnemyId.GohmaGel),
            EnemyCombatSourceDescriptor.Uncounted, 0, "gohmaGel.s:enemyCode46"), actor,
            EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.GohmaGel, variant).DamageQuarters,
            actor.TakeSwordHit, actor.TakeBurnHit, actor.ApplySwordKnockback, world.OnSoundRequested),
        collisionZ: () => actor.ZHigh), IFixedRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame);
    public override void OnFinished(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.Retire();
        base.OnFinished(spawns);
    }
}
