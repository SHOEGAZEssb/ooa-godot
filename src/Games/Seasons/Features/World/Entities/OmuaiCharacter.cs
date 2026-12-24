namespace Oracles;

// ENEMY $72. Each of the three slots owns one pool reservation. The last
// remaining Omuai alone enters enemyBoss_dead.
internal sealed partial class OmuaiCharacter : CarryableBossCharacter, ITerrainShadowSource
{
    private const byte PoolOrWalkMode = 0x82, LiftOrJumpMode = 0xc1, TerrainEffectsMask = 0x40;
    private const int EdgeSpeed = 0x19, EdgeTargetYOffset = 2;
    private const byte Pool = 0xfa, Reserved = 0xfb, Occupied = 0xfe;
    private const int SurfaceDelay = 90, HoldFrames = 120, StruggleFrames = 45,
        HopFrames = 140, HopGravity = 0x12, DiveGravity = 0x18, ReturnGravity = 0x10,
        HopSpeedZ = -0x200, ReturnSpeedZ = -0x180, DiveSpeedZ = -0x1a0;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly PoisonMothData _data;
    private readonly EnemyTerrainMovement _movement;
    private int _counter, _angle, _speedZ, _edge, _hops;
    private byte _pool;
    private Vector2 _target;
    private bool _hit, _dying, _deathReady, _terrainEffects, _ordinaryDeath;
    internal override bool OrdinaryDeath => _ordinaryDeath;
    int? ITerrainShadowSource.TerrainShadowZHigh => _terrainEffects ? ZFixed >> 8 : null;
    internal override bool Grabbable => State is 4 or 11;
    internal override int Weight => 3;
    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => (Grabbable || State is >= 12 and <= 15) && Health > 0 && base.CollisionEnabled;

    internal OmuaiCharacter(ImportedEnemyDefinition record, Vector2 position, RoomEntityManager world,
        OracleRoomData room, PoisonMothData data)
    {
        _world = world;
        _room = room;
        _data = data;
        _movement = new(this, room);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), positionedOam:true, deferNativeInitialization: true);
        Visible = false;
        Name = "Omuai";
    }
    protected override void CompleteKnockbackDeath() => _deathReady = true;
    internal override bool TakeSwordHit(Vector2 origin, int damage)
    {
        if (Grabbable || !TakeDeferredNoKnockbackHit(origin, damage)) return false;
        _hit = true;
        return true;
    }
    internal override bool TakeBurnHit(int damage) => TakeSwordHit(Position, damage);
    internal override void AcceptedSwordHit(Vector2 origin, EnemyKnockbackStrength strength) =>
        ApplySwordNoKnockback(origin, strength);

    internal override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns, Action publish, Action drop)
    {
        bool justHit = NativeHitPending;
        if (IsDead || BeginFrame(continueDuringHitAndKnockback:true) && !_deathReady) return;
        if (State == 0) ConsumeNativeStandardInit(_world.Random);
        // JUST_HIT runs the ordinary species state even at zero health.
        // NO_HEALTH is dispatched on the next visit.
        if (Health == 0 && !justHit)
        {
            if (!_dying && _world.Entities<OmuaiCharacter>().Any(other => other != this && !other.IsDead))
            {
                _ordinaryDeath = true;
                Finish();
                spawns.Add(new EnemyDeathPuffSpawn(Position, EnemyId: SeasonsEnemyId.Omuai,
                    DecrementsRoomCount: true, DropsItem: false, ZHigh: ZFixed >> 8));
                return;
            }
            _counter = AdvanceBossDeath(_world, SeasonsEnemyId.Omuai, ref _dying, _counter, spawns);
            return;
        }
        switch (State)
        {
            case 0:
                _world.RuntimeState.SetField("wEnemyIDToLoadExtraGfx", SeasonsEnemyId.Omuai);
                _world.InitializeBossRoom();
                State = 8;
                return;
            case 2:
                UpdateGrab(drop);
                return;
            case 8:
                if (!_world.BossShuttersClosed()) return;
                _counter = SurfaceDelay;
                State = 9;
                _world.SetNativeActiveMusic(SoundId.MusMiniboss);
                _world.OnSoundRequested(SoundId.MusMiniboss);
                return;
            case 9:
                if (--_counter != 0) return;
                _counter = 1;
                byte packed = (byte)((_world.Random.Next().Value & 0x7f) + 0x10);
                if (_room.GetPackedStorageMetatile(packed) != Pool) return;
                _pool = packed;
                Position = Center(_pool) + (Position - Position.Floor());
                SetPool(Occupied);
                State = 10;
                _counter = SurfaceDelay;
                RestartAnimation(0);
                Visible = true;
                SetDrawMode(PoolOrWalkMode);
                return;
            case 10:
                Block(frame.Player);
                if (--_counter != 0) break;
                State = 11;
                RestartAnimation(1);
                return;
            case 11:
            case 4:
                bool attracted = frame.ScentSeedTarget.HasValue;
                if (State == 11 && attracted) { State = 4; RestartAnimation(6); return; }
                if (State == 4 && !attracted || AnimationParameter == 0xff) { Submerge(); return; }
                Block(frame.Player);
                publish();
                if (Animation.ConsumeParameter() != 0)
                    TrySpawnNativePart(new ZoraFireSpawn(Position.Floor() + Vector2.Up * 4, PartId.GopongaProjectile, 1), spawns);
                break;
            case 12:
                if (--_counter == 0) { State = 13; _speedZ = ReturnSpeedZ; return; }
                if (UpdateHeight(ref _speedZ, HopGravity)) Jump();
                _movement.MoveAtAngle(_angle, ObjectSpeed.Speedc0, allowHoles:false);
                break;
            case 13:
                if (!UpdateHeight(ref _speedZ, ReturnGravity))
                {
                    if (_speedZ == 0) RestartAnimation(4);
                    return;
                }
                ChoosePool();
                State = 14;
                SetDrawMode(PoolOrWalkMode);
                break;
            case 14:
                AdvanceAnimation();
                if (Position.Floor() != _target) { MoveToEdge(ObjectSpeed.Speed100); return; }
                State = _hit ? 16 : 15;
                _speedZ = DiveSpeedZ;
                _hops = 0;
                SetDrawMode(LiftOrJumpMode);
                RestartAnimation(5);
                NextEdge();
                return;
            case 15:
                if (AnimationParameter != 0xff) break;
                if (!UpdateHeight(ref _speedZ, ReturnGravity))
                {
                    // func_4d36 admits targetX-1..targetX and targetY-3..targetY-2.
                    // The same adjusted Y is left in B for ecom_moveTowardPosition.
                    Vector2 landingTarget = _target - Vector2.Down * EdgeTargetYOffset;
                    Vector2 delta = Position.Floor() - landingTarget;
                    if (delta.X is < -1 or > 0 || delta.Y is < -1 or > 0)
                        MoveToEdge(EdgeSpeed, landingTarget);
                    return;
                }
                _speedZ = ReturnSpeedZ;
                if (_hit || _hops >= 3) State = 16;
                else _hops++;
                RestartAnimation(5);
                NextEdge();
                return;
            case 16:
                State = 17;
                _angle = ((_edge + 1) & 3) * 8;
                break;
            case 17:
                if (AnimationParameter != 0xff) break;
                if (UpdateHeight(ref _speedZ, DiveGravity)) Submerge();
                else Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speed80, _angle).PrecisePosition;
                return;
            default: throw new InvalidOperationException($"ENEMY $72 state ${State:x2}.");
        }
        AdvanceAnimation();
    }

    // Object.visible bit 6 survives the throw until @stateD lands.
    private void SetDrawMode(byte mode)
    {
        ZIndex = ObjectDrawPriority.FromVisible(mode);
        _terrainEffects = (mode & TerrainEffectsMask) != 0;
    }

    private void Block(Player link) => LinkObjectBlocking.PreventPassing(link, Position.Floor(), 6, 6);
    private void UpdateGrab(Action drop)
    {
        switch (Substate)
        {
            case 0:
                _world.RuntimeState.SetField("wLinkGrabState2", 0x30);
                _counter = HoldFrames;
                Substate = 1;
                SetPool(Pool);
                RestartAnimation(3);
                SetDrawMode(LiftOrJumpMode);
                return;
            case 1:
                if (--_counter == 0) { drop(); return; }
                if (_counter < StruggleFrames) AdvanceAnimation();
                AdvanceAnimation();
                return;
            case 2:
                if ((ZFixed >> 8) == 0)
                {
                    int packed = _room.GetPackedPosition(Position);
                    var other = _world.Entities<OmuaiCharacter>().FirstOrDefault(o =>
                        o != this && _room.GetPackedPosition(o.Position) == packed && _room.GetMetatile(Position) == Occupied);
                    if (other != null) { other.Submerge(); Submerge(); return; }
                    if (_room.GetMetatile(Position) is Pool or Reserved) { Submerge(); return; }
                }
                AdvanceAnimation();
                return;
            case 3:
                State = 12;
                _counter = HopFrames;
                Jump();
                return;
        }
    }

    private void Jump()
    {
        _angle = _world.Random.Next().Value & 31;
        _speedZ = HopSpeedZ;
    }
    private void SetPool(byte tile) => _room.SetStorageTileAndCollision(_pool, tile,
        _room.GetTerrainInfo(Center(_pool)).Collision, _world.AnimationTick());
    private static Vector2 Center(int packed) => new((packed & 15) * 16 + 8, (packed & 0xf0) + 8);
    private void Submerge()
    {
        _world.TryCreateInteraction(new EnemySplashSpawn(Position, HazardType.Water));
        State = 9;
        _hit = false;
        _counter = HoldFrames;
        Visible = false;
        SetPool(Pool);
    }
    private void ChoosePool()
    {
        int here = _room.GetPackedPosition(Position), best = int.MaxValue;
        for (int i = 0; i < _room.HeightInTiles * 16; i++)
        {
            if (_room.GetPackedStorageMetatile((byte)i) != Pool) continue;
            int distance = Math.Abs((here >> 4) - (i >> 4)) + Math.Abs((here & 15) - (i & 15));
            if (distance >= best) continue;
            best = distance;
            _pool = (byte)i;
        }
        SetPool(Reserved);
        _edge = ((OracleObjectMovement.Shared.RelativeAngle(Center(_pool), Position) + 4) & 24) >> 3;
        _target = Center(_pool + (sbyte)_data.Edges[_edge]);
    }
    private void NextEdge()
    {
        _edge = (_edge + 1) & 3;
        _target = OracleObjectMath.AddPackedPosition(_target, (byte)_data.Hops[2*_edge], (byte)_data.Hops[2*_edge+1]);
    }
    private void MoveToEdge(int speed)
    {
        MoveToEdge(speed, _target);
    }
    private void MoveToEdge(int speed, Vector2 target)
    {
        int angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), speed, angle).PrecisePosition;
    }
}
